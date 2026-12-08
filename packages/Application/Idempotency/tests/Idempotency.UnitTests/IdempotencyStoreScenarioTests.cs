using System.Collections.Concurrent;
using Atya.Foundation.Results;
using Microsoft.Extensions.Time.Testing;

namespace Atya.Application.Idempotency.UnitTests;

/// <summary>
/// ATYA-061 interleaved concurrency scenarios. Any <see cref="IIdempotencyStore"/> implementation can derive from this
/// suite; it asserts the store invariants under random interleavings of begin, complete, renew and abandon from many
/// threads, with and without time passing.
/// </summary>
public abstract class IdempotencyStoreScenarioTests
{
    private const int Workers = 8;

    protected FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));

    /// <summary>Gets how many operations each worker performs; durable stores lower it.</summary>
    protected virtual int OperationsPerWorker => 600;

    protected abstract IIdempotencyStore CreateStore(TimeProvider timeProvider);

    [Fact]
    public async Task Interleaved_Operations_Keep_One_Live_Owner_Per_Key_And_Replay_One_Value()
    {
        IIdempotencyStore store = CreateStore(Time);
        string[] keys = Enumerable.Range(0, 6).Select(i => "scenario:frozen:" + i).ToArray();
        var live = new ConcurrentDictionary<string, string>();
        var completions = new ConcurrentDictionary<string, int>();
        var violations = new ConcurrentBag<string>();

        await RunWorkersAsync(async (worker, random) =>
        {
            for (int i = 0; i < OperationsPerWorker; i++)
            {
                var key = new IdempotencyKey(keys[random.Next(keys.Length)]);
                IdempotencyBeginResult<string> begin = await store.TryBeginAsync<string>(key, TimeSpan.FromHours(1), null, CancellationToken.None);
                switch (begin.Status)
                {
                    case IdempotencyBeginStatus.Begun:
                        if (!live.TryAdd(key.Value, begin.Execution!.Fence.Value))
                        {
                            violations.Add("two live owners for " + key.Value);
                        }

                        await FinishAsync(store, begin.Execution!, key, random, live, completions, violations);
                        break;
                    case IdempotencyBeginStatus.Completed:
                        if (begin.Replay!.Result.Value != "v-" + key.Value)
                        {
                            violations.Add("replay of " + key.Value + " returned " + begin.Replay.Result.Value);
                        }

                        break;
                    case IdempotencyBeginStatus.InProgress:
                        break;
                    default:
                        violations.Add("unexpected status " + begin.Status);
                        break;
                }
            }
        });

        violations.Should().BeEmpty();
        completions.Values.Should().OnlyContain(count => count == 1, "a key is completed at most once");
        live.Should().BeEmpty("every owner finished");
    }

    [Fact]
    public async Task Interleaved_Operations_With_Expiring_Leases_Complete_A_Key_At_Most_Once_And_Never_Re_Execute()
    {
        IIdempotencyStore store = CreateStore(Time);
        string[] keys = Enumerable.Range(0, 6).Select(i => "scenario:expiring:" + i).ToArray();
        var completions = new ConcurrentDictionary<string, int>();
        var firstValue = new ConcurrentDictionary<string, string>();
        var violations = new ConcurrentBag<string>();
        using var stop = new CancellationTokenSource();

        Task clock = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                Time.Advance(TimeSpan.FromSeconds(7));
                await Task.Delay(1, TestContext.Current.CancellationToken);
            }
        }, TestContext.Current.CancellationToken);

        await RunWorkersAsync(async (worker, random) =>
        {
            for (int i = 0; i < OperationsPerWorker; i++)
            {
                var key = new IdempotencyKey(keys[random.Next(keys.Length)]);
                IdempotencyBeginResult<string> begin = await store.TryBeginAsync<string>(key, TimeSpan.FromSeconds(20), null, CancellationToken.None);
                if (begin.IsBegun)
                {
                    IdempotencyExecution execution = begin.Execution!;
                    string value = "by-" + execution.Fence.Value;
                    switch (random.Next(4))
                    {
                        case 0:
                            // A crashed owner: never finalizes; the lease lapses and a new owner supersedes it.
                            break;
                        case 1:
                            await store.AbandonAsync(execution, CancellationToken.None);
                            break;
                        default:
                            await store.RenewAsync(execution, TimeSpan.FromSeconds(30), CancellationToken.None);
                            IdempotencyTransition transition = await store.CompleteAsync(execution, Result.Success(value), TimeSpan.FromDays(30), CancellationToken.None);
                            if (transition == IdempotencyTransition.Applied)
                            {
                                completions.AddOrUpdate(key.Value, 1, (_, count) => count + 1);
                                firstValue.TryAdd(key.Value, value);
                            }

                            break;
                    }
                }
                else if (begin.IsCompleted && firstValue.TryGetValue(key.Value, out string? expected) && begin.Replay!.Result.Value != expected)
                {
                    violations.Add("replay of " + key.Value + " changed from " + expected + " to " + begin.Replay.Result.Value);
                }
            }
        });

        await stop.CancelAsync();
        await clock;

        violations.Should().BeEmpty();
        completions.Values.Should().OnlyContain(count => count == 1, "a completed key is replayed, never completed again, inside its replay window");
    }

    [Fact]
    public async Task A_Stale_Owner_Racing_A_New_Owner_Can_Never_Overwrite_The_New_Result()
    {
        for (int round = 0; round < 40; round++)
        {
            IIdempotencyStore store = CreateStore(Time);
            var key = new IdempotencyKey("scenario:stale:" + round);
            IdempotencyExecution stale = (await store.TryBeginAsync<string>(key, TimeSpan.FromSeconds(10), null, CancellationToken.None)).Execution!;
            Time.Advance(TimeSpan.FromSeconds(11));
            IdempotencyExecution current = (await store.TryBeginAsync<string>(key, TimeSpan.FromSeconds(10), null, CancellationToken.None)).Execution!;
            using var barrier = new Barrier(2);

            Task<IdempotencyTransition> late = Task.Run(async () =>
            {
                barrier.SignalAndWait();
                return await store.CompleteAsync(stale, Result.Success("stale"), TimeSpan.FromMinutes(5), CancellationToken.None);
            });
            Task<IdempotencyTransition> fresh = Task.Run(async () =>
            {
                barrier.SignalAndWait();
                return await store.CompleteAsync(current, Result.Success("fresh"), TimeSpan.FromMinutes(5), CancellationToken.None);
            });
            await Task.WhenAll(late, fresh);

            (await late).Should().Be(IdempotencyTransition.Superseded);
            (await fresh).Should().Be(IdempotencyTransition.Applied);
            (await store.TryBeginAsync<string>(key, TimeSpan.FromSeconds(10), null, CancellationToken.None)).Replay!.Result.Value.Should().Be("fresh");
        }
    }

    private static async Task FinishAsync(
        IIdempotencyStore store,
        IdempotencyExecution execution,
        IdempotencyKey key,
        Random random,
        ConcurrentDictionary<string, string> live,
        ConcurrentDictionary<string, int> completions,
        ConcurrentBag<string> violations)
    {
        // Release our claim on the key in the bookkeeping BEFORE the store transition, so a racing owner that the
        // store legitimately admits right after is never reported as a second live owner.
        live.TryRemove(key.Value, out _);
        if (random.Next(3) == 0)
        {
            if (await store.AbandonAsync(execution, CancellationToken.None) != IdempotencyTransition.Applied)
            {
                violations.Add("a live owner could not abandon " + key.Value);
            }

            return;
        }

        await store.RenewAsync(execution, TimeSpan.FromHours(1), CancellationToken.None);
        IdempotencyTransition transition = await store.CompleteAsync(execution, Result.Success("v-" + key.Value), TimeSpan.FromDays(30), CancellationToken.None);
        if (transition == IdempotencyTransition.Applied)
        {
            completions.AddOrUpdate(key.Value, 1, (_, count) => count + 1);
        }
        else
        {
            violations.Add("a live owner's completion was " + transition + " for " + key.Value);
        }
    }

    private static async Task RunWorkersAsync(Func<int, Random, Task> body)
    {
        using var barrier = new Barrier(Workers);
        Task[] workers = Enumerable.Range(0, Workers).Select(worker => Task.Run(async () =>
        {
            var random = new Random(1000 + worker);
            barrier.SignalAndWait();
            await body(worker, random);
        })).ToArray();
        await Task.WhenAll(workers);
    }
}

public sealed class InMemoryIdempotencyStoreScenarioTests : IdempotencyStoreScenarioTests
{
    protected override IIdempotencyStore CreateStore(TimeProvider timeProvider) => new InMemoryIdempotencyStore(timeProvider);
}
