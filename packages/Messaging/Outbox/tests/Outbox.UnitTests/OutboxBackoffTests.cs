using Atya.Messaging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Atya.Messaging.Outbox.UnitTests;

/// <summary>
/// ATYA-061 backoff schedule tests: the delay after the n-th failure is min(Max, Initial * Factor^(n-1)), the row is
/// not claimable before it, and it is terminal when attempts are exhausted. Jitter is disabled so they are exact.
/// </summary>
public sealed class OutboxBackoffTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<double, double, double> Schedules { get; } = new()
    {
        { 5, 2, 900 },
        { 1, 3, 10 },
        { 2, 1, 600 },
        { 1, 1.5, 3600 },
        { 30, 10, 120 },
    };

    [Theory]
    [MemberData(nameof(Schedules))]
    public async Task The_Delay_After_Each_Failure_Follows_The_Capped_Exponential_Schedule(double initialSeconds, double factor, double maxSeconds)
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var registry = new OutboxContractRegistry().Register<Ping>("ping");
        var store = new InMemoryOutboxStore(time);
        await new OutboxPublisher<Ping>(store, time, new OutboxMessageSerializer(registry)).PublishAsync(new Ping("x"), null, Ct);
        var options = new OutboxRelayOptions { MaxAttempts = 12 };
        options.Backoff.Initial = TimeSpan.FromSeconds(initialSeconds);
        options.Backoff.Factor = factor;
        options.Backoff.Max = TimeSpan.FromSeconds(maxSeconds);
        options.Backoff.JitterFactor = 0;
        var relay = new OutboxRelay(store, new AlwaysFailing(), time, registry, options);

        for (int failure = 1; failure <= 11; failure++)
        {
            DateTimeOffset before = time.GetUtcNow();
            (await relay.PublishPendingAsync(Ct)).FailedCount.Should().Be(1);

            double expected = Math.Min(maxSeconds, initialSeconds * Math.Pow(factor, failure - 1));
            OutboxMessage row = store.Messages.Single();
            (row.NextAttemptAt - before).TotalSeconds.Should().BeApproximately(expected, 0.001, "failure {0}", failure);
            row.AttemptCount.Should().Be(failure);
            row.Status.Should().Be(OutboxMessageStatus.Pending);

            time.Advance(row.NextAttemptAt - before - TimeSpan.FromMilliseconds(1));
            (await relay.PublishPendingAsync(Ct)).AttemptedCount.Should().Be(0, "one millisecond early is still before NextAttemptAt");
            time.Advance(TimeSpan.FromMilliseconds(1));
        }

        (await relay.PublishPendingAsync(Ct)).TerminalCount.Should().Be(1, "the twelfth failure exhausts MaxAttempts");
        store.Messages.Single().Status.Should().Be(OutboxMessageStatus.Failed);
    }

    [Fact]
    public async Task A_Single_Allowed_Attempt_Is_Terminal_On_The_First_Failure()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var registry = new OutboxContractRegistry().Register<Ping>("ping");
        var store = new InMemoryOutboxStore(time);
        await new OutboxPublisher<Ping>(store, time, new OutboxMessageSerializer(registry)).PublishAsync(new Ping("x"), null, Ct);
        var relay = new OutboxRelay(store, new AlwaysFailing(), time, registry, new OutboxRelayOptions { MaxAttempts = 1 });

        OutboxRelayResult result = await relay.PublishPendingAsync(Ct);

        result.TerminalCount.Should().Be(1);
        store.Messages.Single().Status.Should().Be(OutboxMessageStatus.Failed);
    }

    [Fact]
    public async Task A_Failure_Of_One_Row_Does_Not_Delay_Or_Fail_Its_Neighbours()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var registry = new OutboxContractRegistry().Register<Ping>("ping");
        var store = new InMemoryOutboxStore(time);
        var publisher = new OutboxPublisher<Ping>(store, time, new OutboxMessageSerializer(registry));
        foreach (string id in new[] { "ok-1", "bad", "ok-2" })
        {
            await publisher.PublishAsync(new Ping(id), null, Ct);
        }

        var options = new OutboxRelayOptions();
        options.Backoff.JitterFactor = 0;
        OutboxRelayResult result = await new OutboxRelay(store, new FailingFor("bad"), time, registry, options).PublishPendingAsync(Ct);

        result.PublishedCount.Should().Be(2);
        result.FailedCount.Should().Be(1);
        store.Messages.Count(m => m.Status == OutboxMessageStatus.Published).Should().Be(2);
        store.Messages.Single(m => m.Status == OutboxMessageStatus.Pending).NextAttemptAt.Should().Be(time.GetUtcNow().AddSeconds(5));
    }

    private sealed record Ping(string Id);

    private sealed class AlwaysFailing : IMessagePublisher
    {
        public ValueTask PublishAsync(Type messageType, object message, MessagePublishOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("down");
    }

    private sealed class FailingFor : IMessagePublisher
    {
        private readonly string _id;

        public FailingFor(string id) => _id = id;

        public ValueTask PublishAsync(Type messageType, object message, MessagePublishOptions? options = null, CancellationToken cancellationToken = default) =>
            message is Ping ping && ping.Id == _id ? throw new InvalidOperationException("down") : ValueTask.CompletedTask;
    }
}
