using Atya.Application.Idempotency;
using Atya.Foundation.Results;
using Atya.Messaging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Atya.Messaging.Outbox.UnitTests;

public sealed class InMemoryOutboxStoreScenarioTests : OutboxStoreScenarioTests
{
    protected override IOutboxStore CreateStore(TimeProvider timeProvider) => new InMemoryOutboxStore(timeProvider);
}

/// <summary>
/// ATYA-061: the duplicate-delivery path end to end. The outbox is at-least-once, so a failed acknowledgement
/// redelivers the same message; a consumer that keys <see cref="IdempotentExecutor"/> by the message id runs its effect once.
/// </summary>
public sealed class OutboxDuplicateDeliveryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_Redelivered_Message_Is_Applied_Once_When_The_Consumer_Keys_Idempotency_By_Message_Id()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var registry = new OutboxContractRegistry().Register<Charge>("charge");
        var store = new AckFailsFirstStore(new InMemoryOutboxStore(time));
        await new OutboxPublisher<Charge>(store, time, new OutboxMessageSerializer(registry)).PublishAsync(new Charge("order-1", 25m), new MessagePublishOptions("msg-1", null), Ct);
        var executor = new IdempotentExecutor(new InMemoryIdempotencyStore(time), time);
        int charged = 0;
        int deliveries = 0;
        var consumer = new ChargeConsumer(executor, () => { charged++; }, () => deliveries++);
        var options = new OutboxRelayOptions();
        options.Backoff.JitterFactor = 0;
        var relay = new OutboxRelay(store, consumer, time, registry, options);

        await relay.PublishPendingAsync(Ct);
        time.Advance(options.ClaimLease + TimeSpan.FromSeconds(1));
        await relay.PublishPendingAsync(Ct);

        deliveries.Should().Be(2, "the outbox is at-least-once");
        charged.Should().Be(1, "the consumer is idempotent on the message id");
    }

    private sealed record Charge(string OrderId, decimal Amount);

    private sealed class ChargeConsumer : IMessagePublisher
    {
        private readonly IdempotentExecutor _executor;
        private readonly Action _effect;
        private readonly Action _delivered;

        public ChargeConsumer(IdempotentExecutor executor, Action effect, Action delivered)
        {
            _executor = executor;
            _effect = effect;
            _delivered = delivered;
        }

        public async ValueTask PublishAsync(Type messageType, object message, MessagePublishOptions? options = null, CancellationToken cancellationToken = default)
        {
            _delivered();
            Result<string> result = await _executor.ExecuteAsync<string>(
                new IdempotencyKey("charge:" + options!.MessageId),
                _ =>
                {
                    _effect();
                    return ValueTask.FromResult(Result.Success("charged"));
                },
                cancellationToken: cancellationToken);
            result.IsSuccess.Should().BeTrue();
        }
    }

    private sealed class AckFailsFirstStore : IOutboxStore
    {
        private readonly IOutboxStore _inner;
        private int _acks;

        public AckFailsFirstStore(IOutboxStore inner) => _inner = inner;

        public bool IsEphemeral => _inner.IsEphemeral;

        public ValueTask AddAsync(OutboxMessage message, CancellationToken cancellationToken = default) => _inner.AddAsync(message, cancellationToken);

        public ValueTask<OutboxClaim> ClaimAsync(int maxCount, TimeSpan lease, string owner, CancellationToken cancellationToken = default) =>
            _inner.ClaimAsync(maxCount, lease, owner, cancellationToken);

        public ValueTask<OutboxTransition> RenewAsync(OutboxClaimToken token, TimeSpan extension, CancellationToken cancellationToken = default) =>
            _inner.RenewAsync(token, extension, cancellationToken);

        public ValueTask<OutboxTransition> MarkPublishedAsync(OutboxClaimToken token, string id, CancellationToken cancellationToken = default) =>
            Interlocked.Increment(ref _acks) == 1 ? throw new InvalidOperationException("ack down") : _inner.MarkPublishedAsync(token, id, cancellationToken);

        public ValueTask<OutboxTransition> MarkFailedAsync(OutboxClaimToken token, string id, OutboxFailure failure, DateTimeOffset? nextAttemptAt, bool terminal, CancellationToken cancellationToken = default) =>
            _inner.MarkFailedAsync(token, id, failure, nextAttemptAt, terminal, cancellationToken);
    }
}
