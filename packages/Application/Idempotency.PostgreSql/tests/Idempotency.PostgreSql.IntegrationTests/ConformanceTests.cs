using Atya.Application.Idempotency.UnitTests;
using Atya.Data.PostgreSql.Testing;
using Npgsql;

namespace Atya.Application.Idempotency.PostgreSql.IntegrationTests;

/// <summary>
/// A per-test schema in the shared container, plus the stores that run over it.
/// </summary>
internal sealed class IdempotencyDatabase : IAsyncDisposable
{
    private readonly NpgsqlDataSource _admin;

    private IdempotencyDatabase(string connectionString, NpgsqlDataSource admin, string schema)
    {
        ConnectionString = connectionString;
        _admin = admin;
        Schema = schema;
    }

    internal string ConnectionString { get; }

    internal string Schema { get; }

    internal NpgsqlDataSource Admin => _admin;

    internal static async Task<IdempotencyDatabase> CreateAsync(string image)
    {
        string connectionString = await PostgresTestContainers.GetConnectionStringAsync(image);
        NpgsqlDataSource admin = PostgresTestContainers.CreateDataSource(connectionString);
        string schema = PostgresTestContainers.NewSchemaName();
        await PostgresIdempotencySchema.ApplyAsync(admin, schema);
        return new IdempotencyDatabase(connectionString, admin, schema);
    }

    internal PostgresIdempotencyStore CreateStore(TimeProvider timeProvider, NpgsqlDataSource? dataSource = null, Action<PostgresIdempotencyStoreOptions>? configure = null)
    {
        var options = new PostgresIdempotencyStoreOptions { Schema = Schema };
        configure?.Invoke(options);
        return new PostgresIdempotencyStore(dataSource ?? _admin, timeProvider, options);
    }

    public ValueTask DisposeAsync() => _admin.DisposeAsync();
}

public abstract class PostgresIdempotencyStoreConformanceTests : IdempotencyStoreConformanceTests, IAsyncDisposable
{
    private IdempotencyDatabase? _database;

    protected abstract string Image { get; }

    protected override IIdempotencyStore CreateStore(TimeProvider timeProvider)
    {
        _database ??= IdempotencyDatabase.CreateAsync(Image).GetAwaiter().GetResult();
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

public sealed class Postgres15IdempotencyStoreConformanceTests : PostgresIdempotencyStoreConformanceTests
{
    protected override string Image => PostgresTestContainers.Postgres15;

    [Fact]
    public void Store_IsNotEphemeral() => CreateStore(Time).IsEphemeral.Should().BeFalse();
}

public sealed class Postgres18IdempotencyStoreConformanceTests : PostgresIdempotencyStoreConformanceTests
{
    protected override string Image => PostgresTestContainers.Postgres18;

    [Fact]
    public void Store_IsNotEphemeral() => CreateStore(Time).IsEphemeral.Should().BeFalse();
}

public abstract class PostgresIdempotencyStoreScenarioTests : IdempotencyStoreScenarioTests, IAsyncDisposable
{
    private IdempotencyDatabase? _database;

    protected abstract string Image { get; }

    protected override int OperationsPerWorker => 120;

    protected override IIdempotencyStore CreateStore(TimeProvider timeProvider)
    {
        _database ??= IdempotencyDatabase.CreateAsync(Image).GetAwaiter().GetResult();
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

public sealed class Postgres15IdempotencyStoreScenarioTests : PostgresIdempotencyStoreScenarioTests
{
    protected override string Image => PostgresTestContainers.Postgres15;
}

public sealed class Postgres18IdempotencyStoreScenarioTests : PostgresIdempotencyStoreScenarioTests
{
    protected override string Image => PostgresTestContainers.Postgres18;
}
