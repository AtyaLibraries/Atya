using Atya.Foundation.Results;
using Microsoft.Extensions.Time.Testing;

namespace Atya.Application.Idempotency.UnitTests;

/// <summary>
/// ATYA-061 scenarios: the ADR-12 outcome table as one table-driven test over both completion policies, and the
/// duplicate-delivery path (a retried message is executed once).
/// </summary>
public sealed class IdempotentExecutorScenarioTests
{
    private static readonly IdempotencyKey s_key = new("orders:create:7");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<IdempotencyCompletionPolicy, string, bool> Adr12Table { get; } = new()
    {
        { IdempotencyCompletionPolicy.SuccessOnly, "success", true },
        { IdempotencyCompletionPolicy.SuccessAndFailure, "success", true },
        { IdempotencyCompletionPolicy.SuccessOnly, "failure-result", false },
        { IdempotencyCompletionPolicy.SuccessAndFailure, "failure-result", true },
        { IdempotencyCompletionPolicy.SuccessOnly, "exception", false },
        { IdempotencyCompletionPolicy.SuccessAndFailure, "exception", false },
        { IdempotencyCompletionPolicy.SuccessOnly, "caller-cancellation", false },
        { IdempotencyCompletionPolicy.SuccessAndFailure, "caller-cancellation", false },
    };

    [Theory]
    [MemberData(nameof(Adr12Table))]
    public async Task Adr12_Outcome_Table_Decides_Whether_The_Next_Caller_Replays_Or_Re_Executes(
        IdempotencyCompletionPolicy policy,
        string outcome,
        bool replayed)
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var store = new InMemoryIdempotencyStore(time);
        var executor = new IdempotentExecutor(store, time, new IdempotencyExecutorOptions { CompletionPolicy = policy });
        using var cancelled = new CancellationTokenSource();
        int runs = 0;

        try
        {
            await executor.ExecuteAsync<string>(
                s_key,
                async token =>
                {
                    runs++;
                    switch (outcome)
                    {
                        case "failure-result":
                            return Result.Failure<string>("x.failed", "failed", ErrorKind.Conflict);
                        case "exception":
                            throw new InvalidOperationException("boom");
                        case "caller-cancellation":
                            await cancelled.CancelAsync();
                            token.ThrowIfCancellationRequested();
                            return Result.Success("unreachable");
                        default:
                            return Result.Success("first");
                    }
                },
                cancellationToken: cancelled.Token);
        }
        catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException)
        {
            // The operation's own exception is rethrown to the caller; the key must be released below.
        }

        Result<string> next = await executor.ExecuteAsync<string>(s_key, _ => ValueTask.FromResult(Result.Success("second")), cancellationToken: Ct);

        runs.Should().Be(1);
        if (replayed)
        {
            (next.IsSuccess ? next.Value : next.Error.Code).Should().Be(outcome == "failure-result" ? "x.failed" : "first");
            store.Count.Should().Be(1);
        }
        else
        {
            next.Value.Should().Be("second", "the key was released, so the next caller executes");
        }
    }

    [Fact]
    public async Task A_Message_Delivered_Twice_Is_Executed_Once_And_Both_Deliveries_Get_The_Same_Result()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var executor = new IdempotentExecutor(new InMemoryIdempotencyStore(time), time);
        var messageId = new IdempotencyKey("message:7f3a");
        int effects = 0;

        Result<string> first = await executor.ExecuteAsync<string>(messageId, _ => { effects++; return ValueTask.FromResult(Result.Success("charged")); }, cancellationToken: Ct);
        time.Advance(TimeSpan.FromMinutes(20));
        Result<string> redelivery = await executor.ExecuteAsync<string>(messageId, _ => { effects++; return ValueTask.FromResult(Result.Success("charged-again")); }, cancellationToken: Ct);

        effects.Should().Be(1);
        first.Value.Should().Be("charged");
        redelivery.Value.Should().Be("charged");
    }

    [Fact]
    public async Task Racing_Duplicate_Deliveries_Execute_The_Effect_Once()
    {
        for (int round = 0; round < 100; round++)
        {
            var executor = new IdempotentExecutor(new InMemoryIdempotencyStore(TimeProvider.System), TimeProvider.System);
            var key = new IdempotencyKey("racing:" + round);
            int effects = 0;
            using var barrier = new Barrier(6);

            Task<Result<string>>[] deliveries = Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
            {
                barrier.SignalAndWait();
                return await executor.ExecuteAsync<string>(
                    key,
                    async token =>
                    {
                        Interlocked.Increment(ref effects);
                        await Task.Delay(5, token);
                        return Result.Success("done");
                    },
                    cancellationToken: Ct);
            }, Ct)).ToArray();
            Result<string>[] results = await Task.WhenAll(deliveries);

            effects.Should().Be(1);
            results.Count(result => result.IsSuccess).Should().BeGreaterThanOrEqualTo(1);
            // A duplicate that arrives after completion replays the success, so the failures may legitimately be none: assert that no
            // failure carries any code other than "in progress", not that failures exist.
            results.Should().NotContain(result => result.IsFailure && result.Error.Code != IdempotencyErrors.InProgressCode);
            results.Where(result => result.IsSuccess).Should().OnlyContain(result => result.Value == "done");
        }
    }
}
