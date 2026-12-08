using System.Collections.Concurrent;
using Atya.Messaging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Atya.Messaging.Outbox.UnitTests;

/// <summary>
/// ATYA-061 scenarios. Any <see cref="IOutboxStore"/> implementation can derive from this suite: relay lease renewal,
/// cancellation mid-batch, duplicate delivery after a failed acknowledgement, and interleaved concurrency with random
/// claim, renew, publish and fail operations from many threads.
/// </summary>
public abstract class OutboxStoreScenarioTests
{
    private const int Workers = 6;

    protected FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));

    /// <summary>Gets how many rows the interleaving tests push through the store; durable stores lower it.</summary>
    protected virtual int Rows => 600;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected abstract IOutboxStore CreateStore(TimeProvider timeProvider);

    [Fact]
    public async Task The_Relay_Renews_The_Claim_Before_Publishing_When_Under_Half_The_Lease_Remains()
    {
        IOutboxStore store = CreateStore(Time);
        var registry = new OutboxContractRegistry().Register<Ping>("ping");
        await AddPingsAsync(store, registry, 3);
        var options = new OutboxRelayOptions { ClaimLease = TimeSpan.FromSeconds(10) };
        options.Backoff.JitterFactor = 0;
        var thiefClaims = new List<int>();
        var transport = new RecordingTransport(() =>
        {
            Time.Advance(TimeSpan.FromSeconds(6));
            thiefClaims.Add(store.ClaimAsync(10, TimeSpan.FromSeconds(10), "thief", CancellationToken.None).AsTask().GetAwaiter().GetResult().Messages.Count);
        });

        OutboxRelayResult result = await new OutboxRelay(store, transport, Time, registry, options).PublishPendingAsync(Ct);

        result.PublishedCount.Should().Be(3);
        result.ClaimLostCount.Should().Be(0);
        thiefClaims.Should().OnlyContain(count => count == 0, "a renewed claim cannot be stolen; without renewal the lease would have lapsed after 10 seconds");
        transport.Delivered.Should().HaveCount(3);
    }

    [Fact]
    public async Task Cancelling_Mid_Batch_Redelivers_Only_The_Row_That_Was_Not_Acknowledged_And_Everything_After_It()
    {
        IOutboxStore store = CreateStore(Time);
        var registry = new OutboxContractRegistry().Register<Ping>("ping");
        await AddPingsAsync(store, registry, 5);
        using var cancel = new CancellationTokenSource();
        int deliveries = 0;
        var transport = new RecordingTransport(() =>
        {
            if (++deliveries == 2)
            {
                cancel.Cancel();
            }
        });
        var options = new OutboxRelayOptions();
        options.Backoff.JitterFactor = 0;
        var relay = new OutboxRelay(store, transport, Time, registry, options);

        Func<Task> cancelledPass = async () => await relay.PublishPendingAsync(cancel.Token);

        await cancelledPass.Should().ThrowAsync<OperationCanceledException>();
        transport.Delivered.Should().HaveCount(2, "delivery stopped at the cancellation point");
        (await store.ClaimAsync(10, TimeSpan.FromMinutes(1), "x", Ct)).Messages.Should().BeEmpty("the abandoned claim is still live");

        Time.Advance(options.ClaimLease + TimeSpan.FromSeconds(1));
        OutboxRelayResult second = await relay.PublishPendingAsync(Ct);

        second.PublishedCount.Should().Be(4, "row 1 was acknowledged; row 2 (delivered, not acknowledged) and rows 3 to 5 are redelivered");
        transport.Delivered.GroupBy(id => id).Select(group => group.Count()).OrderBy(count => count).Should().Equal(1, 1, 1, 1, 2);
        (await store.ClaimAsync(10, TimeSpan.FromMinutes(1), "x", Ct)).Messages.Should().BeEmpty("nothing is left pending");
    }

    [Fact]
    public async Task A_Failed_Acknowledgement_Redelivers_The_Same_Message_Id_And_Never_Records_A_Failure()
    {
        IOutboxStore inner = CreateStore(Time);
        var failing = new AckFailingOnce(inner);
        var registry = new OutboxContractRegistry().Register<Ping>("ping");
        await AddPingsAsync(failing, registry, 1);
        var transport = new RecordingTransport(() => { });
        var options = new OutboxRelayOptions();
        options.Backoff.JitterFactor = 0;
        var relay = new OutboxRelay(failing, transport, Time, registry, options);

        OutboxRelayResult first = await relay.PublishPendingAsync(Ct);
        first.PublishedCount.Should().Be(1);
        first.FailedCount.Should().Be(0, "a failed acknowledgement is not a delivery failure");
        (await relay.PublishPendingAsync(Ct)).AttemptedCount.Should().Be(0, "the claim is live until the lease lapses");

        Time.Advance(options.ClaimLease + TimeSpan.FromSeconds(1));
        OutboxRelayResult second = await relay.PublishPendingAsync(Ct);
        Time.Advance(options.ClaimLease + TimeSpan.FromSeconds(1));
        OutboxRelayResult third = await relay.PublishPendingAsync(Ct);

        second.PublishedCount.Should().Be(1);
        third.AttemptedCount.Should().Be(0, "the second acknowledgement succeeded");
        transport.DeliveredMessageIds.Should().HaveCount(2).And.OnlyContain(id => id == transport.DeliveredMessageIds[0], "both deliveries carry the same MessageId, which consumers use as the idempotency key");
    }

    [Fact]
    public async Task Interleaved_Operations_Move_Every_Row_To_Exactly_One_Terminal_State_With_No_Shared_Live_Claims()
    {
        IOutboxStore store = CreateStore(Time);
        var terminal = new ConcurrentDictionary<string, int>();
        var live = new ConcurrentDictionary<string, string>();
        var violations = new ConcurrentBag<string>();

        await RunAsync(store, terminal, live, violations, crashes: false, advanceTime: false);

        violations.Should().BeEmpty();
        terminal.Should().HaveCount(Rows);
        terminal.Values.Should().OnlyContain(count => count == 1);
    }

    [Fact]
    public async Task Interleaved_Operations_With_Crashing_Relays_And_Lapsing_Leases_Still_Reach_One_Terminal_State_Per_Row()
    {
        IOutboxStore store = CreateStore(Time);
        var terminal = new ConcurrentDictionary<string, int>();
        var violations = new ConcurrentBag<string>();

        await RunAsync(store, terminal, live: null, violations, crashes: true, advanceTime: true);

        violations.Should().BeEmpty();
        terminal.Should().HaveCount(Rows, "rows held by a crashed relay are reclaimed when the lease lapses");
        terminal.Values.Should().OnlyContain(count => count == 1, "a stale relay's acknowledgement is ClaimLost, never a second terminal state");
    }

    private async Task AddPingsAsync(IOutboxStore store, OutboxContractRegistry registry, int count)
    {
        var publisher = new OutboxPublisher<Ping>(store, Time, new OutboxMessageSerializer(registry));
        for (int i = 0; i < count; i++)
        {
            await publisher.PublishAsync(new Ping("p" + i), new MessagePublishOptions("m-" + i, null), Ct);
        }
    }

    private async Task RunAsync(
        IOutboxStore store,
        ConcurrentDictionary<string, int> terminal,
        ConcurrentDictionary<string, string>? live,
        ConcurrentBag<string> violations,
        bool crashes,
        bool advanceTime)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        int added = 0;
        int rows = Rows;

        Task producer = Task.Run(async () =>
        {
            for (int i = 0; i < rows; i++)
            {
                await store.AddAsync(NewRow("row-" + i), CancellationToken.None);
                Interlocked.Increment(ref added);
                if (i % 7 == 0)
                {
                    await Task.Yield();
                }
            }
        });

        Task clock = Task.Run(async () =>
        {
            while (advanceTime && !deadline.IsCancellationRequested && terminal.Count < rows)
            {
                Time.Advance(TimeSpan.FromSeconds(3));
                await Task.Delay(1, TestContext.Current.CancellationToken);
            }
        }, TestContext.Current.CancellationToken);

        using var barrier = new Barrier(Workers);
        Task[] consumers = Enumerable.Range(0, Workers).Select(worker => Task.Run(async () =>
        {
            var random = new Random(700 + worker);
            barrier.SignalAndWait();
            while (terminal.Count < rows && !deadline.IsCancellationRequested)
            {
                OutboxClaim claim = await store.ClaimAsync(random.Next(1, 9), TimeSpan.FromSeconds(10), "w" + worker, CancellationToken.None);
                if (claim.Messages.Count == 0)
                {
                    await Task.Yield();
                    continue;
                }

                foreach (OutboxMessage message in claim.Messages)
                {
                    if (message.Status != OutboxMessageStatus.Claimed || message.ClaimToken != claim.Token)
                    {
                        violations.Add("a claimed row came back as " + message.Status);
                    }

                    if (live is not null && !live.TryAdd(message.Id, claim.Token.Value))
                    {
                        violations.Add(message.Id + " is in two live claims");
                    }
                }

                foreach (OutboxMessage message in claim.Messages)
                {
                    int roll = random.Next(100);
                    if (crashes && roll < 8)
                    {
                        break;
                    }

                    if (roll % 11 == 0)
                    {
                        await store.RenewAsync(claim.Token, TimeSpan.FromSeconds(10), CancellationToken.None);
                    }

                    if (roll % 13 == 0 && await store.MarkPublishedAsync(new OutboxClaimToken("not-a-real-token"), message.Id, CancellationToken.None) == OutboxTransition.Applied)
                    {
                        violations.Add("a forged token was accepted for " + message.Id);
                    }

                    live?.TryRemove(message.Id, out _);
                    if (roll < 70)
                    {
                        if (await store.MarkPublishedAsync(claim.Token, message.Id, CancellationToken.None) == OutboxTransition.Applied)
                        {
                            terminal.AddOrUpdate(message.Id, 1, (_, count) => count + 1);
                        }
                    }
                    else
                    {
                        bool final = roll >= 90;
                        OutboxTransition transition = await store.MarkFailedAsync(
                            claim.Token,
                            message.Id,
                            new OutboxFailure("System.Exception", "Exception", null),
                            final ? null : Time.GetUtcNow(),
                            final,
                            CancellationToken.None);
                        if (final && transition == OutboxTransition.Applied)
                        {
                            terminal.AddOrUpdate(message.Id, 1, (_, count) => count + 1);
                        }
                    }
                }
            }
        })).ToArray();

        await Task.WhenAll(consumers);
        await producer;
        await clock;
        deadline.IsCancellationRequested.Should().BeFalse("the run must drain every row before the deadline");
        added.Should().Be(rows);
    }

    private OutboxMessage NewRow(string id) =>
        new(id, "ping", 1, "{}", "m-" + id, null, null, Time.GetUtcNow());

    private sealed record Ping(string Id);

    private sealed class RecordingTransport : IMessagePublisher
    {
        private readonly Action _onPublish;

        public RecordingTransport(Action onPublish) => _onPublish = onPublish;

        public List<string> Delivered { get; } = [];

        public List<string> DeliveredMessageIds { get; } = [];

        public ValueTask PublishAsync(Type messageType, object message, MessagePublishOptions? options = null, CancellationToken cancellationToken = default)
        {
            Delivered.Add(((Ping)message).Id);
            DeliveredMessageIds.Add(options!.MessageId!);
            _onPublish();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class AckFailingOnce : IOutboxStore
    {
        private readonly IOutboxStore _inner;
        private int _failures;

        public AckFailingOnce(IOutboxStore inner) => _inner = inner;

        public bool IsEphemeral => _inner.IsEphemeral;

        public ValueTask AddAsync(OutboxMessage message, CancellationToken cancellationToken = default) => _inner.AddAsync(message, cancellationToken);

        public ValueTask<OutboxClaim> ClaimAsync(int maxCount, TimeSpan lease, string owner, CancellationToken cancellationToken = default) =>
            _inner.ClaimAsync(maxCount, lease, owner, cancellationToken);

        public ValueTask<OutboxTransition> RenewAsync(OutboxClaimToken token, TimeSpan extension, CancellationToken cancellationToken = default) =>
            _inner.RenewAsync(token, extension, cancellationToken);

        public ValueTask<OutboxTransition> MarkPublishedAsync(OutboxClaimToken token, string id, CancellationToken cancellationToken = default) =>
            Interlocked.Increment(ref _failures) == 1 ? throw new InvalidOperationException("ack down") : _inner.MarkPublishedAsync(token, id, cancellationToken);

        public ValueTask<OutboxTransition> MarkFailedAsync(OutboxClaimToken token, string id, OutboxFailure failure, DateTimeOffset? nextAttemptAt, bool terminal, CancellationToken cancellationToken = default) =>
            _inner.MarkFailedAsync(token, id, failure, nextAttemptAt, terminal, cancellationToken);
    }
}
