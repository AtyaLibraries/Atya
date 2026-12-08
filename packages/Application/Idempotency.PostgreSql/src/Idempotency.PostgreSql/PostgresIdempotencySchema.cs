using System.Data.Common;
using Atya.Data.PostgreSql.Internal;

namespace Atya.Application.Idempotency.PostgreSql;

/// <summary>
/// The versioned, idempotent SQL scripts that create the idempotency schema.
/// </summary>
public static class PostgresIdempotencySchema
{
    /// <summary>
    /// The newest script version.
    /// </summary>
    public const int CurrentVersion = 1;

    /// <summary>
    /// Returns the SQL text of one script version for a schema, to save as a migration in the adopter's own tool.
    /// </summary>
    /// <param name="schema">The schema name; a lower-case PostgreSQL identifier.</param>
    /// <param name="version">The script version, from 1 to <see cref="CurrentVersion"/>.</param>
    /// <returns>The script.</returns>
    public static string GetScript(string schema, int version)
    {
        if (version < 1 || version > CurrentVersion)
        {
            throw new ArgumentOutOfRangeException(nameof(version), version, "Unknown script version.");
        }

        return PostgresSupport.LoadScript(typeof(PostgresIdempotencySchema).Assembly, "Atya.Application.Idempotency.PostgreSql.Sql.idempotency.v1.sql", schema);
    }

    /// <summary>
    /// Applies every script. For tests and development only: it needs DDL rights, so production should apply
    /// <see cref="GetScript"/> through its migration tool.
    /// </summary>
    /// <param name="dataSource">The data source.</param>
    /// <param name="schema">The schema name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the scripts have run.</returns>
    public static async Task ApplyAsync(DbDataSource dataSource, string schema = "atya", CancellationToken cancellationToken = default)
    {
        for (int version = 1; version <= CurrentVersion; version++)
        {
            await PostgresSupport.ApplyAsync(dataSource, GetScript(schema, version), cancellationToken).ConfigureAwait(false);
        }
    }
}
