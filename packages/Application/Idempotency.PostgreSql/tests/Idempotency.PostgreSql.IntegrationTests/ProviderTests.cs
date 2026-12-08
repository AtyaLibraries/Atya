using System.Collections.Concurrent;
using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Serialization;
using Atya.Data.PostgreSql.Testing;
using Atya.Foundation.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace Atya.Application.Idempotency.PostgreSql.IntegrationTests;

public sealed record OrderDto(string Id, decimal Total, IReadOnlyList<string> Lines);

[JsonSerializable(typeof(OrderDto))]
internal sealed partial class OrderJsonContext : JsonSerializerContext
{
}

public abstract class PostgresIdempotencyProviderTests : IAsyncDisposable
{
    private IdempotencyDatabase? _database;

    protected abstract string Image { get; }

    protected FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Executors_Over_Separate_Pools_Run_The_Operation_Once_Per_Key_And_Share_The_Result()
    {
        IdempotencyDatabase database = await DatabaseAsync();
        NpgsqlDataSource[] sources = Enumerable.Range(0, 16).Select(_ => PostgresTestContainers.CreateDataSource(database.ConnectionString)).ToArray();
        try
        {
            IdempotentExecutor[] executors = sources
                .Select(source => new IdempotentExecutor(database.CreateStore(TimeProvider.System, source), TimeProvider.System))
                .ToArray();

            for (int round = 0; round < 200; round++)
            {
                int runs = 0;
                var key = new IdempotencyKey("order:" + round);
                using var barrier = new Barrier(executors.Length);

                Task<Result<string>>[] calls = executors
                    .Select(executor => Task.Run(async () =>
                    {
                        barrier.SignalAndWait();
                        while (true)
                        {
                            Result<string> result = await executor.ExecuteAsync<string>(
                                key,
                                async token =>
                                {
                                    Interlocked.Increment(ref runs);
                                    await Task.Delay(15, token);
                                    return Result.Success("done-" + round);
                                },
                                cancellationToken: Ct);
                            if (result.IsFailure && result.Error.Code == IdempotencyErrors.InProgressCode)
                            {
                                await Task.Delay(5, Ct);
                                continue;
                            }

                            return result;
                        }
                    }, Ct))
                    .ToArray();
                Result<string>[] results = await Task.WhenAll(calls);

                runs.Should().Be(1, "round {0} must run the operation exactly once", round);
                results.Should().OnlyContain(result => result.IsSuccess && result.Value == "done-" + round);
            }
        }
        finally
        {
            foreach (NpgsqlDataSource source in sources)
            {
                await source.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task Begin_And_Abandon_Interleaving_Never_Returns_A_Wrong_Status()
    {
        IdempotencyDatabase database = await DatabaseAsync();
        PostgresIdempotencyStore store = database.CreateStore(TimeProvider.System);
        var key = new IdempotencyKey("contended");
        var statuses = new ConcurrentBag<IdempotencyBeginStatus>();
        int abandonedOk = 0;

        Task[] workers = Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            for (int i = 0; i < 150; i++)
            {
                try
                {
                    IdempotencyBeginResult<string> begin = await store.TryBeginAsync<string>(key, TimeSpan.FromMinutes(1), null, Ct);
                    statuses.Add(begin.Status);
                    if (begin.IsBegun)
                    {
                        (await store.AbandonAsync(begin.Execution!, Ct)).Should().Be(IdempotencyTransition.Applied);
                        Interlocked.Increment(ref abandonedOk);
                    }
                }
                catch (InvalidOperationException)
                {
                    // Exhausted retries throw rather than return a wrong status.
                }
            }
        }, Ct)).ToArray();
        await Task.WhenAll(workers);

        statuses.Should().OnlyContain(status => status == IdempotencyBeginStatus.Begun || status == IdempotencyBeginStatus.InProgress);
        statuses.Should().Contain(IdempotencyBeginStatus.Begun);
        abandonedOk.Should().BePositive();
    }

    [Fact]
    public async Task Success_Results_Round_Trip_Through_The_Database()
    {
        IdempotencyDatabase database = await DatabaseAsync();
        PostgresIdempotencyStore store = database.CreateStore(Time);
        var key = new IdempotencyKey("round-trip");
        var order = new OrderDto("o-1", 12.50m, ["a", "b"]);

        var begin = await store.TryBeginAsync<OrderDto>(key, TimeSpan.FromMinutes(1), "fp", Ct);
        (await store.CompleteAsync(begin.Execution!, Result.Success(order), TimeSpan.FromMinutes(10), Ct)).Should().Be(IdempotencyTransition.Applied);
        var replay = await store.TryBeginAsync<OrderDto>(key, TimeSpan.FromMinutes(1), "fp", Ct);

        replay.IsCompleted.Should().BeTrue();
        replay.Replay!.Result.Value.Should().BeEquivalentTo(order);
        replay.Replay.CompletedAtUtc.Should().Be(Time.GetUtcNow());
        replay.Replay.ExpiresAtUtc.Should().Be(Time.GetUtcNow().AddMinutes(10));
    }

    [Fact]
    public async Task Failure_Results_Keep_Kind_Target_And_Nested_Details()
    {
        IdempotencyDatabase database = await DatabaseAsync();
        PostgresIdempotencyStore store = database.CreateStore(Time);
        var key = new IdempotencyKey("failure");
        var error = new Error(
            "orders.invalid",
            "The order is invalid.",
            "order",
            [new Error("orders.line", "Line is invalid.", "lines[0]", [new Error("orders.sku", "Unknown SKU.", "lines[0].sku", kind: ErrorKind.NotFound)], ErrorKind.Validation)],
            ErrorKind.Conflict);

        var begin = await store.TryBeginAsync<string>(key, TimeSpan.FromMinutes(1), null, Ct);
        await store.CompleteAsync(begin.Execution!, Result.Failure<string>(error), TimeSpan.FromMinutes(1), Ct);
        var replay = await store.TryBeginAsync<string>(key, TimeSpan.FromMinutes(1), null, Ct);

        replay.Replay!.Result.IsFailure.Should().BeTrue();
        replay.Replay.Result.Error.Should().Be(error);
    }

    [Fact]
    public async Task A_Source_Generated_Serializer_Context_Can_Be_Plugged_In()
    {
        IdempotencyDatabase database = await DatabaseAsync();
        PostgresIdempotencyStore store = database.CreateStore(
            Time,
            configure: options => options.SerializerOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web) { TypeInfoResolver = OrderJsonContext.Default });
        var key = new IdempotencyKey("generated");
        var order = new OrderDto("o-2", 3m, ["x"]);

        var begin = await store.TryBeginAsync<OrderDto>(key, TimeSpan.FromMinutes(1), null, Ct);
        await store.CompleteAsync(begin.Execution!, Result.Success(order), TimeSpan.FromMinutes(1), Ct);

        (await store.TryBeginAsync<OrderDto>(key, TimeSpan.FromMinutes(1), null, Ct)).Replay!.Result.Value.Should().BeEquivalentTo(order);
    }

    [Fact]
    public async Task A_Changed_Value_Type_Gives_PayloadMismatch_Not_An_Exception()
    {
        IdempotencyDatabase database = await DatabaseAsync();
        PostgresIdempotencyStore store = database.CreateStore(Time);
        var key = new IdempotencyKey("type-change");
        var begin = await store.TryBeginAsync<string>(key, TimeSpan.FromMinutes(1), null, Ct);
        await store.CompleteAsync(begin.Execution!, Result.Success("text"), TimeSpan.FromMinutes(1), Ct);

        var other = await store.TryBeginAsync<OrderDto>(key, TimeSpan.FromMinutes(1), null, Ct);

        other.Status.Should().Be(IdempotencyBeginStatus.PayloadMismatch);
    }

    [Fact]
    public async Task A_Different_Request_Fingerprint_Gives_PayloadMismatch()
    {
        IdempotencyDatabase database = await DatabaseAsync();
        PostgresIdempotencyStore store = database.CreateStore(Time);
        var key = new IdempotencyKey("fingerprint");
        await store.TryBeginAsync<string>(key, TimeSpan.FromMinutes(1), "one", Ct);

        (await store.TryBeginAsync<string>(key, TimeSpan.FromMinutes(1), "two", Ct)).Status.Should().Be(IdempotencyBeginStatus.PayloadMismatch);
        (await store.TryBeginAsync<string>(key, TimeSpan.FromMinutes(1), "one", Ct)).Status.Should().Be(IdempotencyBeginStatus.InProgress);
    }

    [Fact]
    public async Task Very_Long_And_Unicode_Keys_Work_Because_The_Primary_Key_Is_A_Hash()
    {
        IdempotencyDatabase database = await DatabaseAsync();
        PostgresIdempotencyStore store = database.CreateStore(Time);
        var key = new IdempotencyKey(new string('k', 100_000) + "é中");

        var begin = await store.TryBeginAsync<string>(key, TimeSpan.FromMinutes(1), null, Ct);
        await store.CompleteAsync(begin.Execution!, Result.Success("ok"), TimeSpan.FromMinutes(1), Ct);

        (await store.TryBeginAsync<string>(key, TimeSpan.FromMinutes(1), null, Ct)).Replay!.Result.Value.Should().Be("ok");
    }

    [Fact]
    public async Task Schema_Scripts_Are_Idempotent_And_Work_In_A_Custom_Schema()
    {
        IdempotencyDatabase database = await DatabaseAsync();
        string custom = PostgresTestContainers.NewSchemaName();

        await PostgresIdempotencySchema.ApplyAsync(database.Admin, custom, Ct);
        await PostgresIdempotencySchema.ApplyAsync(database.Admin, custom, Ct);

        (await ScalarAsync(database, "SELECT count(*) FROM \"" + custom + "\".idempotency_entries")).Should().Be(0L);
        (await ScalarAsync(database, "SELECT obj_description('\"" + custom + "\".idempotency_entries'::regclass)")).Should().Be("atya:idempotency:v1");
    }

    [Theory]
    [InlineData("a\"; drop table x; --")]
    [InlineData("Upper")]
    [InlineData("1starts_with_digit")]
    [InlineData("has space")]
    [InlineData("")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task Hostile_Schema_Names_Are_Rejected_Before_Any_Sql_Runs(string schema)
    {
        IdempotencyDatabase database = await DatabaseAsync();

        Func<Task> apply = () => PostgresIdempotencySchema.ApplyAsync(database.Admin, schema, Ct);
        Func<PostgresIdempotencyStore> construct = () => database.CreateStore(Time, configure: options => options.Schema = schema);

        await apply.Should().ThrowAsync<ArgumentException>();
        construct.Should().Throw<ArgumentException>();
        new Action(() => PostgresIdempotencySchema.GetScript(schema, 1)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task Purge_Deletes_Only_Entries_Past_The_Grace_And_Respects_The_Batch_Size()
    {
        IdempotencyDatabase database = await DatabaseAsync();
        PostgresIdempotencyStore store = database.CreateStore(Time);
        for (int i = 0; i < 25; i++)
        {
            var begin = await store.TryBeginAsync<string>(new IdempotencyKey("old-" + i), TimeSpan.FromMinutes(1), null, Ct);
            await store.CompleteAsync(begin.Execution!, Result.Success("v"), TimeSpan.FromMinutes(1), Ct);
        }

        var live = await store.TryBeginAsync<string>(new IdempotencyKey("live"), TimeSpan.FromHours(1), null, Ct);
        live.IsBegun.Should().BeTrue();

        Time.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromMinutes(4));
        (await store.PurgeExpiredAsync(10, Ct)).Should().Be(0, "the entries expired less than the 5 minute grace ago");

        Time.Advance(TimeSpan.FromMinutes(2));
        (await store.PurgeExpiredAsync(10, Ct)).Should().Be(25);
        (await ScalarAsync(database, "SELECT count(*) FROM \"" + database.Schema + "\".idempotency_entries")).Should().Be(1L);
    }

    [Fact]
    public async Task A_Late_Completion_Inside_The_Purge_Grace_Still_Lands()
    {
        IdempotencyDatabase database = await DatabaseAsync();
        PostgresIdempotencyStore store = database.CreateStore(Time);
        var begin = await store.TryBeginAsync<string>(new IdempotencyKey("slow"), TimeSpan.FromSeconds(10), null, Ct);
        Time.Advance(TimeSpan.FromMinutes(1));
        await store.PurgeExpiredAsync(100, Ct);

        (await store.CompleteAsync(begin.Execution!, Result.Success("late"), TimeSpan.FromMinutes(1), Ct)).Should().Be(IdempotencyTransition.Applied);
    }

    [Fact]
    public async Task Persisted_Value_Types_Never_Contain_An_Assembly_Name()
    {
        IdempotencyDatabase database = await DatabaseAsync();
        PostgresIdempotencyStore store = database.CreateStore(Time);
        var begin = await store.TryBeginAsync<List<OrderDto>>(new IdempotencyKey("generic"), TimeSpan.FromMinutes(1), null, Ct);
        await store.CompleteAsync(begin.Execution!, Result.Success(new List<OrderDto>()), TimeSpan.FromMinutes(1), Ct);

        object? valueType = await ScalarAsync(database, "SELECT value_type FROM \"" + database.Schema + "\".idempotency_entries");

        valueType.Should().Be("System.Collections.Generic.List<Atya.Application.Idempotency.PostgreSql.IntegrationTests.OrderDto>");
        ((string)valueType!).Should().NotContain("Version=").And.NotContain("PublicKeyToken").And.NotContain("Culture=");
    }

    private static async Task<object?> ScalarAsync(IdempotencyDatabase database, string sql)
    {
        await using DbCommand command = database.Admin.CreateCommand(sql);
        object? value = await command.ExecuteScalarAsync(Ct);
        return value is DBNull ? null : value;
    }

    private async Task<IdempotencyDatabase> DatabaseAsync() =>
        _database ??= await IdempotencyDatabase.CreateAsync(Image);
}

public sealed class Postgres15IdempotencyProviderTests : PostgresIdempotencyProviderTests
{
    protected override string Image => PostgresTestContainers.Postgres15;
}

public sealed class Postgres18IdempotencyProviderTests : PostgresIdempotencyProviderTests
{
    protected override string Image => PostgresTestContainers.Postgres18;
}

public sealed class IdempotencyRegistrationTests
{
    [Fact]
    public void Registration_Resolves_A_Singleton_Store_Over_The_Keyed_Data_Source()
    {
        using NpgsqlDataSource dataSource = NpgsqlDataSource.Create("Host=localhost;Database=none");
        var services = new ServiceCollection();
        services.AddKeyedSingleton<DbDataSource>("orders", dataSource);
        services.AddAtyaPostgresIdempotencyStore(options =>
        {
            options.Schema = "orders";
            options.DataSourceServiceKey = "orders";
        });

        using ServiceProvider provider = services.BuildServiceProvider();

        provider.GetRequiredService<IIdempotencyStore>().Should().BeOfType<PostgresIdempotencyStore>().Which.IsEphemeral.Should().BeFalse();
        provider.GetRequiredService<PostgresIdempotencyStore>().Should().BeSameAs(provider.GetRequiredService<IIdempotencyStore>());
    }

    [Fact]
    public void Registration_Validates_The_Options_Eagerly()
    {
        var services = new ServiceCollection();

        new Action(() => services.AddAtyaPostgresIdempotencyStore(options => options.Schema = "Bad Schema")).Should().Throw<ArgumentException>();
        new Action(() => services.AddAtyaPostgresIdempotencyStore(options => options.PurgeGrace = TimeSpan.FromSeconds(-1))).Should().Throw<ArgumentOutOfRangeException>();
    }
}
