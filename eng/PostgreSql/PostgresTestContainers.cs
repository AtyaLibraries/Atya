using System.Collections.Concurrent;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Atya.Data.PostgreSql.Testing;

/// <summary>
/// Shared PostgreSQL containers for the adapter integration tests (a linked source file, compiled into each test
/// project). One container per image is started lazily and reused by every test; the Testcontainers reaper removes it.
/// </summary>
internal static class PostgresTestContainers
{
    /// <summary>The oldest supported PostgreSQL major, pinned by digest.</summary>
    internal const string Postgres15 = "postgres:15-alpine@sha256:4d19eae3dfa404d597863062ea78fcf2874839e43ea13b5e04716d57aa081c2c";

    /// <summary>The newest supported PostgreSQL major, pinned by digest.</summary>
    internal const string Postgres18 = "postgres:18-alpine@sha256:4239b4eefbca93fc6c8acc998198c6fdccfdf74d1c05f4aebf882998bdc01411";

    private static readonly ConcurrentDictionary<string, Lazy<Task<string>>> s_containers = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets a value indicating whether a missing Docker must fail the run instead of skipping it.
    /// </summary>
    internal static bool DockerRequired =>
        string.Equals(Environment.GetEnvironmentVariable("ATYA_REQUIRE_DOCKER"), "1", StringComparison.Ordinal);

    /// <summary>
    /// Returns the connection string of the shared container for an image, starting it on first use. When Docker is
    /// unavailable the calling test is skipped, unless <c>ATYA_REQUIRE_DOCKER=1</c>, which fails it.
    /// </summary>
    /// <param name="image">The image reference.</param>
    /// <returns>The connection string.</returns>
    internal static async Task<string> GetConnectionStringAsync(string image)
    {
        try
        {
            return await s_containers.GetOrAdd(image, static key => new Lazy<Task<string>>(() => StartAsync(key))).Value.ConfigureAwait(false);
        }
        catch (Exception exception) when (!DockerRequired && exception is not OperationCanceledException)
        {
            Assert.Skip("Docker is not available for Testcontainers: " + exception.GetType().Name + ": " + exception.Message);
            throw;
        }
    }

    /// <summary>
    /// Creates a data source with its own connection pool, like a separate process would have.
    /// </summary>
    /// <param name="connectionString">The connection string.</param>
    /// <returns>The data source.</returns>
    internal static NpgsqlDataSource CreateDataSource(string connectionString) =>
        new NpgsqlDataSourceBuilder(new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = 64 }.ConnectionString).Build();

    internal static string NewSchemaName() => "t_" + Guid.NewGuid().ToString("N");

    private static async Task<string> StartAsync(string image)
    {
        PostgreSqlContainer container = new PostgreSqlBuilder(image).Build();
        await container.StartAsync().ConfigureAwait(false);
        return container.GetConnectionString();
    }
}
