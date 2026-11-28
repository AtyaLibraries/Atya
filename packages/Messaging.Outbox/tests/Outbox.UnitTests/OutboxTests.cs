using System.Text.Json;
using Atya.Messaging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Atya.Messaging.Outbox.UnitTests;

/// <summary>
/// The store contract. Every <see cref="IOutboxStore"/> implementation must pass this suite by deriving from it.
/// </summary>
public abstract class OutboxStoreConformanceTests
{
    protected FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 11, 27, 10, 0, 0, TimeSpan.Zero));

    protected abstract IOutboxStore CreateStore(TimeProvider timeProvider);

    [Fact]
    public async Task Claim_RacingRelays_NeverReceiveTheSameRow()
    {
        for (int round = 0; round < 50; round++)
        {
            IOutboxStore store = CreateStore(Time);
            for (int i = 0; i < 40; i++)
            {
                await store.AddAsync(Row($"r{round}-{i}"), CancellationToken.None);
            }

            using var barrier = new Barrier(6);
            Task<OutboxClaim>[] tasks = Enumerable.Range(0, 6)
                .Select(n => Task.Run(async () =>
                {
                    barrier.SignalAndWait();
                    return await store.ClaimAsync(10, TimeSpan.FromMinutes(1), "relay" + n, CancellationToken.None);
                }, TestContext.Current.CancellationToken))
                .ToArray();
            OutboxClaim[] claims = await Task.WhenAll(tasks);

            string[] ids = claims.SelectMany(c => c.Messages).Select(m => m.Id).ToArray();
            ids.Should().OnlyHaveUniqueItems();
            ids.Length.Should().Be(40);
        }
    }

    [Fact]
    public async Task StaleAcknowledgement_AfterAnotherClaimTookTheRow_IsClaimLost()
    {
        IOutboxStore store = CreateStore(Time);
        await store.AddAsync(Row("a"), CancellationToken.None);
        OutboxClaim first = await store.ClaimAsync(1, TimeSpan.FromSeconds(10), "A", CancellationToken.None);
        Time.Advance(TimeSpan.FromSeconds(11));
        OutboxClaim second = await store.ClaimAsync(1, TimeSpan.FromSeconds(10), "B", CancellationToken.None);

        (await store.MarkPublishedAsync(first.Token, "a", CancellationToken.None)).Should().Be(OutboxTransition.ClaimLost);
        (await store.RenewAsync(first.Token, TimeSpan.FromSeconds(10), CancellationToken.None)).Should().Be(OutboxTransition.ClaimLost);
        (await store.MarkFailedAsync(first.Token, "a", Failure(), Time.GetUtcNow(), false, CancellationToken.None)).Should().Be(OutboxTransition.ClaimLost);
        (await store.MarkPublishedAsync(second.Token, "a", CancellationToken.None)).Should().Be(OutboxTransition.Applied);
    }

    [Fact]
    public async Task UnknownRow_IsNotFound()
    {
        IOutboxStore store = CreateStore(Time);
        OutboxClaim claim = await store.ClaimAsync(1, TimeSpan.FromSeconds(10), "A", CancellationToken.None);

        (await store.MarkPublishedAsync(claim.Token, "missing", CancellationToken.None)).Should().Be(OutboxTransition.NotFound);
    }

    [Fact]
    public async Task Claim_HonoursNextAttemptAt_AndReclaimsExpiredLeases()
    {
        IOutboxStore store = CreateStore(Time);
        await store.AddAsync(Row("a"), CancellationToken.None);
        OutboxClaim claim = await store.ClaimAsync(1, TimeSpan.FromSeconds(10), "A", CancellationToken.None);
        await store.MarkFailedAsync(claim.Token, "a", Failure(), Time.GetUtcNow().AddSeconds(30), false, CancellationToken.None);

        (await store.ClaimAsync(1, TimeSpan.FromSeconds(10), "A", CancellationToken.None)).Messages.Should().BeEmpty();
        Time.Advance(TimeSpan.FromSeconds(30));
        OutboxClaim again = await store.ClaimAsync(1, TimeSpan.FromSeconds(10), "A", CancellationToken.None);
        again.Messages.Should().ContainSingle();
        (await store.ClaimAsync(1, TimeSpan.FromSeconds(10), "B", CancellationToken.None)).Messages.Should().BeEmpty();
        Time.Advance(TimeSpan.FromSeconds(11));
        (await store.ClaimAsync(1, TimeSpan.FromSeconds(10), "B", CancellationToken.None)).Messages.Should().ContainSingle();
    }

    [Fact]
    public async Task Renew_ExtendsTheWholeClaim()
    {
        IOutboxStore store = CreateStore(Time);
        await store.AddAsync(Row("a"), CancellationToken.None);
        await store.AddAsync(Row("b"), CancellationToken.None);
        OutboxClaim claim = await store.ClaimAsync(2, TimeSpan.FromSeconds(10), "A", CancellationToken.None);
        Time.Advance(TimeSpan.FromSeconds(8));

        (await store.RenewAsync(claim.Token, TimeSpan.FromSeconds(30), CancellationToken.None)).Should().Be(OutboxTransition.Applied);
        Time.Advance(TimeSpan.FromSeconds(20));

        (await store.ClaimAsync(2, TimeSpan.FromSeconds(10), "B", CancellationToken.None)).Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task Cancellation_DoesNotReleaseSilently_RowsBecomeClaimableWhenTheLeaseLapses()
    {
        IOutboxStore store = CreateStore(Time);
        await store.AddAsync(Row("a"), CancellationToken.None);
        await store.ClaimAsync(1, TimeSpan.FromSeconds(10), "A", CancellationToken.None);

        (await store.ClaimAsync(1, TimeSpan.FromSeconds(10), "B", CancellationToken.None)).Messages.Should().BeEmpty();
        Time.Advance(TimeSpan.FromSeconds(10));
        (await store.ClaimAsync(1, TimeSpan.FromSeconds(10), "B", CancellationToken.None)).Messages.Should().ContainSingle();
    }

    protected static OutboxMessage Row(string id) =>
        new(id, "orders.placed", 1, "{}", "m-" + id, null, null, new DateTimeOffset(2026, 11, 27, 10, 0, 0, TimeSpan.Zero));

    protected static OutboxFailure Failure() => new("System.Exception", "Exception", "h");
}

public sealed class InMemoryOutboxStoreConformanceTests : OutboxStoreConformanceTests
{
    protected override IOutboxStore CreateStore(TimeProvider timeProvider) => new InMemoryOutboxStore(timeProvider);

    [Fact]
    public void Store_IsEphemeral() => CreateStore(Time).IsEphemeral.Should().BeTrue();
}

public sealed class OutboxRelayTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 27, 10, 0, 0, TimeSpan.Zero));
    private readonly OutboxContractRegistry _registry = new OutboxContractRegistry().Register<OrderPlaced>("orders.placed");

    [Fact]
    public async Task Publisher_StoresContractNameAndNoAssemblyQualifiedName()
    {
        InMemoryOutboxStore store = new(_time);
        await Publisher(store).PublishAsync(new OrderPlaced("o-1"), new MessagePublishOptions("m-1", "c-1", new Dictionary<string, string> { ["tenant"] = "t" }), TestContext.Current.CancellationToken);

        OutboxMessage stored = store.Messages.Should().ContainSingle().Subject;
        stored.ContractName.Should().Be("orders.placed");
        stored.SchemaVersion.Should().Be(1);
        stored.Status.Should().Be(OutboxMessageStatus.Pending);
        stored.OccurredAt.Should().Be(_time.GetUtcNow());
        string everything = JsonSerializer.Serialize(new object?[] { stored.Id, stored.ContractName, stored.Payload, stored.MessageId, stored.CorrelationId, stored.Headers, stored.LastFailure });
        everything.Should().NotContain("Version=").And.NotContain("PublicKeyToken").And.NotContain(typeof(OrderPlaced).Assembly.GetName().Name!);
    }

    [Fact]
    public async Task Relay_PublishesRegisteredType_AndAcknowledges()
    {
        InMemoryOutboxStore store = new(_time);
        await Publisher(store).PublishAsync(new OrderPlaced("o-1"), new MessagePublishOptions("m-1", "c-1"), TestContext.Current.CancellationToken);
        RecordingPublisher transport = new();

        OutboxRelayResult result = await Relay(store, transport).PublishPendingAsync(TestContext.Current.CancellationToken);

        result.PublishedCount.Should().Be(1);
        transport.Published.Should().ContainSingle().Which.Type.Should().Be(typeof(OrderPlaced));
        store.Messages.Single().Status.Should().Be(OutboxMessageStatus.Published);
    }

    [Fact]
    public async Task PoisonMessage_FollowsTheBackoffSchedule_AndIsTerminalAfterMaxAttempts()
    {
        InMemoryOutboxStore store = new(_time);
        await Publisher(store).PublishAsync(new OrderPlaced("o"), null, TestContext.Current.CancellationToken);
        OutboxRelay relay = Relay(store, new ThrowingPublisher());
        DateTimeOffset start = _time.GetUtcNow();
        int[] expectedOffsets = [0, 5, 15, 35, 75];

        for (int attempt = 0; attempt < expectedOffsets.Length; attempt++)
        {
            if (attempt > 0)
            {
                _time.Advance(TimeSpan.FromSeconds(expectedOffsets[attempt] - expectedOffsets[attempt - 1] - 1));
                (await relay.PublishPendingAsync(TestContext.Current.CancellationToken)).AttemptedCount.Should().Be(0, "no claim is possible before NextAttemptAt");
                _time.Advance(TimeSpan.FromSeconds(1));
            }

            _time.GetUtcNow().Should().Be(start.AddSeconds(expectedOffsets[attempt]));
            (await relay.PublishPendingAsync(TestContext.Current.CancellationToken)).AttemptedCount.Should().Be(1);
        }

        OutboxMessage final = store.Messages.Single();
        final.Status.Should().Be(OutboxMessageStatus.Failed);
        final.AttemptCount.Should().Be(5);
        _time.Advance(TimeSpan.FromHours(1));
        (await relay.PublishPendingAsync(TestContext.Current.CancellationToken)).AttemptedCount.Should().Be(0);
    }

    [Fact]
    public async Task UnknownContract_IsTerminalOnFirstSight()
    {
        InMemoryOutboxStore store = new(_time);
        await store.AddAsync(new OutboxMessage("x", "legacy.thing", 1, "{}", "m", null, null, _time.GetUtcNow()), TestContext.Current.CancellationToken);

        OutboxRelayResult result = await Relay(store, new RecordingPublisher()).PublishPendingAsync(TestContext.Current.CancellationToken);

        result.TerminalCount.Should().Be(1);
        store.Messages.Single().Status.Should().Be(OutboxMessageStatus.Failed);
    }

    [Fact]
    public async Task UnknownVersionAndBadPayload_AreTerminal()
    {
        InMemoryOutboxStore store = new(_time);
        await store.AddAsync(new OutboxMessage("v2", "orders.placed", 2, "{}", "m1", null, null, _time.GetUtcNow()), TestContext.Current.CancellationToken);
        await store.AddAsync(new OutboxMessage("bad", "orders.placed", 1, "not json", "m2", null, null, _time.GetUtcNow()), TestContext.Current.CancellationToken);
        await store.AddAsync(new OutboxMessage("null", "orders.placed", 1, "null", "m3", null, null, _time.GetUtcNow()), TestContext.Current.CancellationToken);

        OutboxRelayResult result = await Relay(store, new RecordingPublisher()).PublishPendingAsync(TestContext.Current.CancellationToken);

        result.TerminalCount.Should().Be(3);
    }

    [Fact]
    public async Task HostileExceptionMessages_NeverReachLastFailure_AndTheBoundHolds()
    {
        string[] corpus =
        [
            "Server=tcp:prod.db.example;Password=hunter2;User Id=sa",
            "connect failed amqps://user:secretpass@broker.example.com:5671/vhost",
            "SELECT * FROM users WHERE token='abc123'",
            "Authorization: Bearer abc.def.ghi",
            new string('A', 100_000),
        ];

        foreach (string hostile in corpus)
        {
            InMemoryOutboxStore store = new(_time);
            await Publisher(store).PublishAsync(new OrderPlaced("o"), null, TestContext.Current.CancellationToken);
            OutboxRelayOptions options = Options();
            options.MaxFailureLength = 128;
            options.DescribeFailure = ex => new OutboxFailure(ex.GetType().FullName!, ex.Message, null);
            await new OutboxRelay(store, new ThrowingPublisher(hostile), _time, _registry, options).PublishPendingAsync(TestContext.Current.CancellationToken);

            OutboxFailure failure = store.Messages.Single().LastFailure!;
            failure.Description.Length.Should().BeLessThanOrEqualTo(128);
            failure.Description.Should().NotContain("hunter2").And.NotContain("secretpass").And.NotContain("broker.example").And.NotContain("abc123").And.NotContain("abc.def").And.NotContain("prod.db");
            failure.Handle.Should().NotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public async Task DefaultFailure_PersistsOnlyTheTypeName()
    {
        InMemoryOutboxStore store = new(_time);
        await Publisher(store).PublishAsync(new OrderPlaced("o"), null, TestContext.Current.CancellationToken);

        await Relay(store, new ThrowingPublisher("Password=hunter2")).PublishPendingAsync(TestContext.Current.CancellationToken);

        OutboxFailure failure = store.Messages.Single().LastFailure!;
        failure.Description.Should().Be(nameof(InvalidOperationException));
        failure.ErrorType.Should().Be(typeof(InvalidOperationException).FullName);
    }

    [Fact]
    public async Task AcknowledgeFailure_DoesNotRecordAFailure_AndTheRowIsResentAfterTheLease()
    {
        InMemoryOutboxStore inner = new(_time);
        await Publisher(inner).PublishAsync(new OrderPlaced("o"), null, TestContext.Current.CancellationToken);
        AckFailingStore store = new(inner);
        RecordingPublisher transport = new();
        OutboxRelay relay = Relay(store, transport);

        await relay.PublishPendingAsync(TestContext.Current.CancellationToken);
        inner.Messages.Single().LastFailure.Should().BeNull();
        inner.Messages.Single().Status.Should().Be(OutboxMessageStatus.Claimed);
        _time.Advance(TimeSpan.FromMinutes(3));
        store.Fail = false;
        await relay.PublishPendingAsync(TestContext.Current.CancellationToken);

        transport.Published.Should().HaveCount(2);
        inner.Messages.Single().Status.Should().Be(OutboxMessageStatus.Published);
    }

    [Fact]
    public async Task CancelledPass_LeavesUnprocessedRowsClaimableAfterTheLease()
    {
        InMemoryOutboxStore store = new(_time);
        for (int i = 0; i < 3; i++)
        {
            await Publisher(store).PublishAsync(new OrderPlaced("o" + i), null, TestContext.Current.CancellationToken);
        }

        using CancellationTokenSource cts = new();
        RecordingPublisher transport = new() { OnPublish = () => cts.Cancel() };
        Func<Task> pass = async () => await Relay(store, transport).PublishPendingAsync(cts.Token);

        await pass.Should().ThrowAsync<OperationCanceledException>();
        _time.Advance(TimeSpan.FromMinutes(3));
        OutboxClaim claim = await store.ClaimAsync(10, TimeSpan.FromMinutes(1), "next", CancellationToken.None);

        claim.Messages.Should().NotBeEmpty();
    }

    [Fact]
    public async Task LostClaim_StopsTheBatch()
    {
        InMemoryOutboxStore inner = new(_time);
        for (int i = 0; i < 3; i++)
        {
            await Publisher(inner).PublishAsync(new OrderPlaced("o" + i), null, TestContext.Current.CancellationToken);
        }

        RecordingPublisher transport = new() { OnPublish = () => { _time.Advance(TimeSpan.FromMinutes(3)); _ = inner.ClaimAsync(10, TimeSpan.FromMinutes(5), "thief", CancellationToken.None).AsTask().Result; } };

        OutboxRelayResult result = await Relay(inner, transport).PublishPendingAsync(TestContext.Current.CancellationToken);

        transport.Published.Should().HaveCount(1);
        result.ClaimLostCount.Should().Be(2);
    }

    [Fact]
    public void Registry_RejectsDuplicatesBadNamesAndLateRegistration()
    {
        OutboxContractRegistry registry = new OutboxContractRegistry().Register<OrderPlaced>("orders.placed");

        Action duplicateName = () => registry.Register<string>("orders.placed");
        Action duplicateType = () => registry.Register<OrderPlaced>("other");
        Action badName = () => registry.Register<int>("Bad Name, Version=1.0");
        registry.TryResolve("orders.placed", 1, out Type? resolved).Should().BeTrue();
        Action late = () => registry.Register<int>("late");

        duplicateName.Should().Throw<InvalidOperationException>();
        duplicateType.Should().Throw<InvalidOperationException>();
        badName.Should().Throw<ArgumentException>();
        late.Should().Throw<InvalidOperationException>();
        resolved.Should().Be(typeof(OrderPlaced));
        registry.TryResolve("nope", 1, out _).Should().BeFalse();
        Action unregistered = () => registry.GetContract(typeof(Guid));
        unregistered.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Options_AreValidated()
    {
        InMemoryOutboxStore store = new(_time);
        OutboxRelayOptions bad = Options();
        bad.Backoff.Factor = 0.5;

        Action action = () => _ = new OutboxRelay(store, new RecordingPublisher(), _time, _registry, bad);

        action.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Jitter_StaysWithinBoundsAndNeverExceedsMax()
    {
        InMemoryOutboxStore store = new(_time);
        await Publisher(store).PublishAsync(new OrderPlaced("o"), null, TestContext.Current.CancellationToken);
        OutboxRelayOptions options = Options();
        options.Backoff.JitterFactor = 0.2;
        await new OutboxRelay(store, new ThrowingPublisher(), _time, _registry, options).PublishPendingAsync(TestContext.Current.CancellationToken);

        TimeSpan delay = store.Messages.Single().NextAttemptAt - _time.GetUtcNow();

        delay.Should().BeGreaterThanOrEqualTo(TimeSpan.FromSeconds(4)).And.BeLessThanOrEqualTo(TimeSpan.FromSeconds(6));
    }

    private OutboxRelayOptions Options()
    {
        OutboxRelayOptions options = new();
        options.Backoff.JitterFactor = 0;
        return options;
    }

    private OutboxRelay Relay(IOutboxStore store, IMessagePublisher transport) =>
        new(store, transport, _time, _registry, Options());

    private OutboxPublisher<OrderPlaced> Publisher(IOutboxStore store) =>
        new(store, _time, new OutboxMessageSerializer(_registry));

    private sealed record OrderPlaced(string OrderId);

    private sealed record PublishedMessage(Type Type, object Message);

    private sealed class RecordingPublisher : IMessagePublisher
    {
        public List<PublishedMessage> Published { get; } = new();

        public Action? OnPublish { get; init; }

        public ValueTask PublishAsync(Type messageType, object message, MessagePublishOptions? options = null, CancellationToken cancellationToken = default)
        {
            Published.Add(new PublishedMessage(messageType, message));
            OnPublish?.Invoke();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ThrowingPublisher : IMessagePublisher
    {
        private readonly string _message;

        public ThrowingPublisher(string message = "transport down") => _message = message;

        public ValueTask PublishAsync(Type messageType, object message, MessagePublishOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(_message);
    }

    private sealed class AckFailingStore : IOutboxStore
    {
        private readonly InMemoryOutboxStore _inner;

        public AckFailingStore(InMemoryOutboxStore inner) => _inner = inner;

        public bool Fail { get; set; } = true;

        public bool IsEphemeral => true;

        public ValueTask AddAsync(OutboxMessage message, CancellationToken cancellationToken = default) => _inner.AddAsync(message, cancellationToken);

        public ValueTask<OutboxClaim> ClaimAsync(int maxCount, TimeSpan lease, string owner, CancellationToken cancellationToken = default) => _inner.ClaimAsync(maxCount, lease, owner, cancellationToken);

        public ValueTask<OutboxTransition> RenewAsync(OutboxClaimToken token, TimeSpan extension, CancellationToken cancellationToken = default) => _inner.RenewAsync(token, extension, cancellationToken);

        public ValueTask<OutboxTransition> MarkPublishedAsync(OutboxClaimToken token, string id, CancellationToken cancellationToken = default) =>
            Fail ? throw new InvalidOperationException("ack down") : _inner.MarkPublishedAsync(token, id, cancellationToken);

        public ValueTask<OutboxTransition> MarkFailedAsync(OutboxClaimToken token, string id, OutboxFailure failure, DateTimeOffset? nextAttemptAt, bool terminal, CancellationToken cancellationToken = default) =>
            _inner.MarkFailedAsync(token, id, failure, nextAttemptAt, terminal, cancellationToken);
    }
}
