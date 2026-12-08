using System.Collections.Concurrent;
using System.Data.Common;
using Atya.Data.PostgreSql.Testing;
using Atya.Messaging.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace Atya.Messaging.Outbox.PostgreSql.IntegrationTests;

public sealed record OrderPlaced(string OrderId);

public sealed class OrderRow
{
    public string Id { get; set; } = string.Empty;
}

public sealed class OrdersDb : DbContext
{
    private readonly string _schema;

    public OrdersDb(DbContextOptions<OrdersDb> options, string schema)
        : base(options)
    {
        _schema = schema;
    }

    public DbSet<OrderRow> Orders => Set<OrderRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OrderRow>().ToTable("orders", _schema).HasKey(order => order.Id);
    }
}

public abstract class PostgresOutboxProviderTests : IAsyncDisposable
{
    private OutboxDatabase? _database;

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
    public async Task Eight_Relays_Over_Separate_Pools_Publish_Every_Row_Exactly_Once()
    {
        OutboxDatabase database = await DatabaseAsync();
        const int total = 5000;
        await SeedAsync(database, total);
        NpgsqlDataSource[] sources = Enumerable.Range(0, 8).Select(_ => PostgresTestContainers.CreateDataSource(database.ConnectionString)).ToArray();
        try
        {
            var claimedIds = new ConcurrentBag<string>();
            int applied = 0;
            using var barrier = new Barrier(sources.Length);

            Task[] relays = sources.Select((source, index) => Task.Run(async () =>
            {
                PostgresOutboxStore store = database.CreateStore(TimeProvider.System, source);
                barrier.SignalAndWait();
                while (true)
                {
                    OutboxClaim claim = await store.ClaimAsync(100, TimeSpan.FromMinutes(5), "relay-" + index, Ct);
                    if (claim.Messages.Count == 0)
                    {
                        return;
                    }

                    foreach (OutboxMessage message in claim.Messages)
                    {
                        claimedIds.Add(message.Id);
                        if (await store.MarkPublishedAsync(claim.Token, message.Id, Ct) == OutboxTransition.Applied)
                        {
                            Interlocked.Increment(ref applied);
                        }
                    }
                }
            }, Ct)).ToArray();
            await Task.WhenAll(relays);

            claimedIds.Should().HaveCount(total);
            claimedIds.Should().OnlyHaveUniqueItems("no row may sit in two valid claims");
            applied.Should().Be(total);
            (await ScalarAsync(database, "SELECT count(*) FROM " + Table(database) + " WHERE status = 1 AND attempt_count = 1")).Should().Be((long)total);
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
    public async Task A_Frozen_Relay_Loses_Its_Claim_And_Its_Rows_Are_Redelivered_Exactly_Once()
    {
        OutboxDatabase database = await DatabaseAsync();
        const int total = 60;
        await SeedAsync(database, total);
        PostgresOutboxStore frozen = database.CreateStore(Time);
        OutboxClaim stale = await frozen.ClaimAsync(total, TimeSpan.FromSeconds(10), "frozen", Ct);
        stale.Messages.Should().HaveCount(total);

        Time.Advance(TimeSpan.FromSeconds(11));
        var delivered = new ConcurrentBag<string>();
        int applied = 0;
        using var barrier = new Barrier(4);
        Task[] live = Enumerable.Range(0, 4).Select(index => Task.Run(async () =>
        {
            PostgresOutboxStore store = database.CreateStore(Time);
            barrier.SignalAndWait();
            while (true)
            {
                OutboxClaim claim = await store.ClaimAsync(7, TimeSpan.FromMinutes(1), "live-" + index, Ct);
                if (claim.Messages.Count == 0)
                {
                    return;
                }

                foreach (OutboxMessage message in claim.Messages)
                {
                    delivered.Add(message.Id);
                    if (await store.MarkPublishedAsync(claim.Token, message.Id, Ct) == OutboxTransition.Applied)
                    {
                        Interlocked.Increment(ref applied);
                    }
                }
            }
        }, Ct)).ToArray();
        await Task.WhenAll(live);

        delivered.Should().HaveCount(total).And.OnlyHaveUniqueItems();
        applied.Should().Be(total);
        foreach (OutboxMessage message in stale.Messages.Take(5))
        {
            (await frozen.MarkPublishedAsync(stale.Token, message.Id, Ct)).Should().Be(OutboxTransition.ClaimLost);
        }

        (await frozen.RenewAsync(stale.Token, TimeSpan.FromSeconds(10), Ct)).Should().Be(OutboxTransition.ClaimLost);
        (await ScalarAsync(database, "SELECT count(*) FROM " + Table(database) + " WHERE status = 1 AND attempt_count = 1")).Should().Be((long)total);
    }

    [Fact]
    public async Task The_Relay_Follows_The_Backoff_Schedule_Then_Parks_A_Poison_Row_As_Failed()
    {
        OutboxDatabase database = await DatabaseAsync();
        PostgresOutboxStore store = database.CreateStore(Time);
        var registry = new OutboxContractRegistry().Register<OrderPlaced>("orders.placed");
        var publisher = new OutboxPublisher<OrderPlaced>(store, Time, new OutboxMessageSerializer(registry));
        await publisher.PublishAsync(new OrderPlaced("o-1"), null, Ct);
        var options = new OutboxRelayOptions();
        options.Backoff.JitterFactor = 0;
        var relay = new OutboxRelay(store, new ThrowingTransport(), Time, registry, options);
        DateTimeOffset start = Time.GetUtcNow();
        int[] offsets = [0, 5, 15, 35, 75];

        for (int attempt = 0; attempt < offsets.Length; attempt++)
        {
            if (attempt > 0)
            {
                Time.Advance(TimeSpan.FromSeconds(offsets[attempt] - offsets[attempt - 1] - 1));
                (await relay.PublishPendingAsync(Ct)).AttemptedCount.Should().Be(0, "no claim is possible before next_attempt_at");
                Time.Advance(TimeSpan.FromSeconds(1));
            }

            Time.GetUtcNow().Should().Be(start.AddSeconds(offsets[attempt]));
            (await relay.PublishPendingAsync(Ct)).AttemptedCount.Should().Be(1);
        }

        (await ScalarAsync(database, "SELECT status FROM " + Table(database))).Should().Be((short)2);
        (await ScalarAsync(database, "SELECT attempt_count FROM " + Table(database))).Should().Be(5);
        Time.Advance(TimeSpan.FromHours(1));
        (await relay.PublishPendingAsync(Ct)).AttemptedCount.Should().Be(0);
    }

    [Fact]
    public async Task Add_Joins_The_Callers_Transaction_On_Commit_And_Rollback()
    {
        OutboxDatabase database = await DatabaseAsync();
        await using NpgsqlConnection connection = await database.Admin.OpenConnectionAsync(Ct);
        DbTransaction? current = null;
        PostgresOutboxStore store = database.CreateStore(Time, currentTransaction: () => current, configure: options => options.RequireTransaction = true);

        current = await connection.BeginTransactionAsync(Ct);
        await store.AddAsync(Row("rolled-back"), Ct);
        await current.RollbackAsync(Ct);
        current = null;
        (await store.ClaimAsync(10, TimeSpan.FromMinutes(1), "r", Ct)).Messages.Should().BeEmpty();

        current = await connection.BeginTransactionAsync(Ct);
        await store.AddAsync(Row("committed"), Ct);
        await current.CommitAsync(Ct);
        current = null;
        (await store.ClaimAsync(10, TimeSpan.FromMinutes(1), "r", Ct)).Messages.Should().ContainSingle().Which.Id.Should().Be("committed");
    }

    [Fact]
    public async Task Add_Without_A_Transaction_Throws_When_One_Is_Required_And_Autocommits_When_Not()
    {
        OutboxDatabase database = await DatabaseAsync();
        PostgresOutboxStore strict = database.CreateStore(Time, configure: options => options.RequireTransaction = true);
        PostgresOutboxStore lax = database.CreateStore(Time);

        Func<Task> strictAdd = async () => await strict.AddAsync(Row("a"), Ct);
        await strictAdd.Should().ThrowAsync<InvalidOperationException>();
        await lax.AddAsync(Row("b"), Ct);

        (await ScalarAsync(database, "SELECT count(*) FROM " + Table(database))).Should().Be(1L);
    }

    [Fact]
    public async Task A_Duplicate_Id_Is_An_ArgumentException()
    {
        OutboxDatabase database = await DatabaseAsync();
        PostgresOutboxStore store = database.CreateStore(Time);
        await store.AddAsync(Row("dup"), Ct);

        Func<Task> again = async () => await store.AddAsync(Row("dup"), Ct);

        await again.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task An_Ef_Core_Transaction_Commits_And_Rolls_Back_The_Business_Row_And_The_Outbox_Row_Together()
    {
        OutboxDatabase database = await DatabaseAsync();
        await using (DbCommand create = database.Admin.CreateCommand(
            "CREATE TABLE \"" + database.Schema + "\".orders (\"Id\" text PRIMARY KEY)"))
        {
            await create.ExecuteNonQueryAsync(Ct);
        }

        var services = new ServiceCollection();
        services.AddSingleton<DbDataSource>(database.Admin);
        services.AddDbContext<OrdersDb>((provider, builder) => builder.UseNpgsql(database.Admin));
        services.AddScoped(provider => new OrdersDb(provider.GetRequiredService<DbContextOptions<OrdersDb>>(), database.Schema));
        services.AddSingleton(Time);
        services.AddSingleton<TimeProvider>(Time);
        services.AddAtyaPostgresOutboxStore(
            provider => provider.GetRequiredService<OrdersDb>().Database.CurrentTransaction?.GetDbTransaction(),
            options => options.Schema = database.Schema);
        var registry = new OutboxContractRegistry().Register<OrderPlaced>("orders.placed");
        await using ServiceProvider root = services.BuildServiceProvider();

        // Commit: both rows exist.
        await using (AsyncServiceScope scope = root.CreateAsyncScope())
        {
            OrdersDb db = scope.ServiceProvider.GetRequiredService<OrdersDb>();
            var publisher = new OutboxPublisher<OrderPlaced>(scope.ServiceProvider.GetRequiredService<IOutboxStore>(), Time, new OutboxMessageSerializer(registry));
            await using var transaction = await db.Database.BeginTransactionAsync(Ct);
            db.Orders.Add(new OrderRow { Id = "o-commit" });
            await db.SaveChangesAsync(Ct);
            await publisher.PublishAsync(new OrderPlaced("o-commit"), null, Ct);
            await transaction.CommitAsync(Ct);
        }

        // Rollback: neither row exists.
        await using (AsyncServiceScope scope = root.CreateAsyncScope())
        {
            OrdersDb db = scope.ServiceProvider.GetRequiredService<OrdersDb>();
            var publisher = new OutboxPublisher<OrderPlaced>(scope.ServiceProvider.GetRequiredService<IOutboxStore>(), Time, new OutboxMessageSerializer(registry));
            await using var transaction = await db.Database.BeginTransactionAsync(Ct);
            db.Orders.Add(new OrderRow { Id = "o-rollback" });
            await db.SaveChangesAsync(Ct);
            await publisher.PublishAsync(new OrderPlaced("o-rollback"), null, Ct);
            await transaction.RollbackAsync(Ct);
        }

        (await ScalarAsync(database, "SELECT count(*) FROM \"" + database.Schema + "\".orders")).Should().Be(1L);
        (await ScalarAsync(database, "SELECT count(*) FROM " + Table(database))).Should().Be(1L);
        (await ScalarAsync(database, "SELECT payload FROM " + Table(database))).Should().BeOfType<string>().Which.Should().Contain("o-commit");

        // Without a transaction the registered store refuses the insert.
        await using AsyncServiceScope bare = root.CreateAsyncScope();
        var barePublisher = new OutboxPublisher<OrderPlaced>(bare.ServiceProvider.GetRequiredService<IOutboxStore>(), Time, new OutboxMessageSerializer(registry));
        Func<Task> unguarded = async () => await barePublisher.PublishAsync(new OrderPlaced("o-bare"), null, Ct);
        await unguarded.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Failed_Rows_Keep_The_Failure_And_Are_Never_Claimed_Again()
    {
        OutboxDatabase database = await DatabaseAsync();
        PostgresOutboxStore store = database.CreateStore(Time);
        await store.AddAsync(Row("poison"), Ct);
        OutboxClaim claim = await store.ClaimAsync(1, TimeSpan.FromMinutes(1), "r", Ct);

        (await store.MarkFailedAsync(claim.Token, "poison", new OutboxFailure("System.Exception", "bad payload", "h-1"), null, true, Ct))
            .Should().Be(OutboxTransition.Applied);
        Time.Advance(TimeSpan.FromDays(1));

        (await store.ClaimAsync(10, TimeSpan.FromMinutes(1), "r", Ct)).Messages.Should().BeEmpty();
        (await ScalarAsync(database, "SELECT last_failure_type || '|' || last_failure_description || '|' || last_failure_handle FROM " + Table(database)))
            .Should().Be("System.Exception|bad payload|h-1");
    }

    [Fact]
    public async Task Schema_Scripts_Are_Idempotent_And_Work_In_A_Custom_Schema()
    {
        OutboxDatabase database = await DatabaseAsync();
        string custom = PostgresTestContainers.NewSchemaName();

        await PostgresOutboxSchema.ApplyAsync(database.Admin, custom, Ct);
        await PostgresOutboxSchema.ApplyAsync(database.Admin, custom, Ct);

        (await ScalarAsync(database, "SELECT count(*) FROM \"" + custom + "\".outbox_messages")).Should().Be(0L);
        (await ScalarAsync(database, "SELECT obj_description('\"" + custom + "\".outbox_messages'::regclass)")).Should().Be("atya:outbox:v1");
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
        OutboxDatabase database = await DatabaseAsync();

        Func<Task> apply = () => PostgresOutboxSchema.ApplyAsync(database.Admin, schema, Ct);
        Func<PostgresOutboxStore> construct = () => database.CreateStore(Time, configure: options => options.Schema = schema);

        await apply.Should().ThrowAsync<ArgumentException>();
        construct.Should().Throw<ArgumentException>();
        new Action(() => PostgresOutboxSchema.GetScript(schema, 1)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task Purge_Deletes_Published_Rows_Past_Retention_And_Keeps_Failed_Rows_By_Default()
    {
        OutboxDatabase database = await DatabaseAsync();
        PostgresOutboxStore store = database.CreateStore(Time);
        for (int i = 0; i < 25; i++)
        {
            await store.AddAsync(Row("p" + i), Ct);
        }

        await store.AddAsync(Row("poison"), Ct);
        OutboxClaim claim = await store.ClaimAsync(100, TimeSpan.FromMinutes(1), "r", Ct);
        foreach (OutboxMessage message in claim.Messages)
        {
            if (message.Id == "poison")
            {
                await store.MarkFailedAsync(claim.Token, message.Id, new OutboxFailure("E", "d", null), null, true, Ct);
            }
            else
            {
                await store.MarkPublishedAsync(claim.Token, message.Id, Ct);
            }
        }

        (await store.PurgeAsync(new PostgresOutboxPurge(TimeSpan.FromHours(1), BatchSize: 10), Ct)).Should().Be(0, "nothing is old enough yet");
        Time.Advance(TimeSpan.FromHours(2));

        (await store.PurgeAsync(new PostgresOutboxPurge(TimeSpan.FromHours(1), BatchSize: 10), Ct)).Should().Be(25);
        (await ScalarAsync(database, "SELECT count(*) FROM " + Table(database))).Should().Be(1L, "the failed row is kept");
        (await store.PurgeAsync(new PostgresOutboxPurge(TimeSpan.FromHours(1), TimeSpan.FromHours(1)), Ct)).Should().Be(1);
        (await ScalarAsync(database, "SELECT count(*) FROM " + Table(database))).Should().Be(0L);
    }

    [Fact]
    public async Task Persisted_Columns_Never_Contain_An_Assembly_Qualified_Name()
    {
        OutboxDatabase database = await DatabaseAsync();
        PostgresOutboxStore store = database.CreateStore(Time);
        var registry = new OutboxContractRegistry().Register<OrderPlaced>("orders.placed");
        await new OutboxPublisher<OrderPlaced>(store, Time, new OutboxMessageSerializer(registry))
            .PublishAsync(new OrderPlaced("o-1"), new MessagePublishOptions("m-1", "c-1", new Dictionary<string, string> { ["tenant"] = "t" }), Ct);

        object? everything = await ScalarAsync(
            database,
            "SELECT contract_name || payload || message_id || coalesce(correlation_id, '') || headers::text FROM " + Table(database));

        ((string)everything!).Should().Contain("orders.placed").And.NotContain("Version=").And.NotContain("PublicKeyToken").And.NotContain(typeof(OrderPlaced).Assembly.GetName().Name!);
    }

    private static OutboxMessage Row(string id) =>
        new(id, "orders.placed", 1, "{}", "m-" + id, null, null, new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));

    private static string Table(OutboxDatabase database) => "\"" + database.Schema + "\".outbox_messages";

    private static async Task SeedAsync(OutboxDatabase database, int count)
    {
        string sql =
            "INSERT INTO " + Table(database) + " (id, contract_name, schema_version, payload, message_id, occurred_at, status, next_attempt_at) " +
            "SELECT 'row-' || g, 'orders.placed', 1, '{}', 'm-' || g, TIMESTAMPTZ '2026-12-09 10:00:00+00', 0, TIMESTAMPTZ '2026-12-09 10:00:00+00' FROM generate_series(1, " + count + ") g";
        await using DbCommand command = database.Admin.CreateCommand(sql);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private static async Task<object?> ScalarAsync(OutboxDatabase database, string sql)
    {
        await using DbCommand command = database.Admin.CreateCommand(sql);
        object? value = await command.ExecuteScalarAsync(Ct);
        return value is DBNull ? null : value;
    }

    private async Task<OutboxDatabase> DatabaseAsync() =>
        _database ??= await OutboxDatabase.CreateAsync(Image);

    private sealed class ThrowingTransport : IMessagePublisher
    {
        public ValueTask PublishAsync(Type messageType, object message, MessagePublishOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("transport down");
    }
}

public sealed class Postgres15OutboxProviderTests : PostgresOutboxProviderTests
{
    protected override string Image => PostgresTestContainers.Postgres15;
}

public sealed class Postgres18OutboxProviderTests : PostgresOutboxProviderTests
{
    protected override string Image => PostgresTestContainers.Postgres18;
}

public sealed class OutboxRegistrationTests
{
    [Fact]
    public void Registration_Resolves_A_Scoped_Store_And_Validates_Options_Eagerly()
    {
        using NpgsqlDataSource dataSource = NpgsqlDataSource.Create("Host=localhost;Database=none");
        var services = new ServiceCollection();
        services.AddSingleton<DbDataSource>(dataSource);
        services.AddAtyaPostgresOutboxStore(_ => null, options => options.Schema = "orders");

        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IOutboxStore>().Should().BeOfType<PostgresOutboxStore>().Which.IsEphemeral.Should().BeFalse();
        new Action(() => new ServiceCollection().AddAtyaPostgresOutboxStore(_ => null, options => options.Schema = "Bad Schema")).Should().Throw<ArgumentException>();
    }
}
