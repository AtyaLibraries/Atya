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
