using Atya.Data.PostgreSql.Testing;
using Atya.Messaging.Outbox.UnitTests;
using Npgsql;

namespace Atya.Messaging.Outbox.PostgreSql.IntegrationTests;

/// <summary>
/// A per-test schema in the shared container, plus the stores that run over it.
/// </summary>
internal sealed class OutboxDatabase : IAsyncDisposable
{
    private OutboxDatabase(string connectionString, NpgsqlDataSource admin, string schema)
    {
        ConnectionString = connectionString;
        Admin = admin;
        Schema = schema;
    }

    internal string ConnectionString { get; }

    internal string Schema { get; }

    internal NpgsqlDataSource Admin { get; }

    internal static async Task<OutboxDatabase> CreateAsync(string image)
    {
        string connectionString = await PostgresTestContainers.GetConnectionStringAsync(image);
        NpgsqlDataSource admin = PostgresTestContainers.CreateDataSource(connectionString);
        string schema = PostgresTestContainers.NewSchemaName();
        await PostgresOutboxSchema.ApplyAsync(admin, schema);
        return new OutboxDatabase(connectionString, admin, schema);
    }

    internal PostgresOutboxStore CreateStore(
        TimeProvider timeProvider,
        NpgsqlDataSource? dataSource = null,
        Func<System.Data.Common.DbTransaction?>? currentTransaction = null,
        Action<PostgresOutboxStoreOptions>? configure = null)
    {
        var options = new PostgresOutboxStoreOptions { Schema = Schema, RequireTransaction = false };
        configure?.Invoke(options);
        return new PostgresOutboxStore(dataSource ?? Admin, timeProvider, options, currentTransaction);
    }

    public ValueTask DisposeAsync() => Admin.DisposeAsync();
}

public abstract class PostgresOutboxStoreConformanceTests : OutboxStoreConformanceTests, IAsyncDisposable
{
    private OutboxDatabase? _database;

    protected abstract string Image { get; }

    protected override IOutboxStore CreateStore(TimeProvider timeProvider)
    {
        _database ??= OutboxDatabase.CreateAsync(Image).GetAwaiter().GetResult();
        return _database.CreateStore(timeProvider);
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }

        GC.SuppressFinalize(this);
    }
}

public sealed class Postgres15OutboxStoreConformanceTests : PostgresOutboxStoreConformanceTests
{
    protected override string Image => PostgresTestContainers.Postgres15;

    [Fact]
    public void Store_IsNotEphemeral() => CreateStore(Time).IsEphemeral.Should().BeFalse();
}

public sealed class Postgres18OutboxStoreConformanceTests : PostgresOutboxStoreConformanceTests
{
    protected override string Image => PostgresTestContainers.Postgres18;

    [Fact]
    public void Store_IsNotEphemeral() => CreateStore(Time).IsEphemeral.Should().BeFalse();
}

public abstract class PostgresOutboxStoreScenarioTests : OutboxStoreScenarioTests, IAsyncDisposable
{
    private OutboxDatabase? _database;

    protected abstract string Image { get; }

    protected override int Rows => 200;

    protected override IOutboxStore CreateStore(TimeProvider timeProvider)
    {
        _database ??= OutboxDatabase.CreateAsync(Image).GetAwaiter().GetResult();
        return _database.CreateStore(timeProvider);
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }

        GC.SuppressFinalize(this);
    }
}

public sealed class Postgres15OutboxStoreScenarioTests : PostgresOutboxStoreScenarioTests
{
    protected override string Image => PostgresTestContainers.Postgres15;
}

public sealed class Postgres18OutboxStoreScenarioTests : PostgresOutboxStoreScenarioTests
{
    protected override string Image => PostgresTestContainers.Postgres18;
}
