using System.Text.Json;
using Atya.Data.PostgreSql.Internal;
using Atya.Foundation.Serialization;

namespace Atya.Application.Idempotency.PostgreSql;

/// <summary>
/// Options for <see cref="PostgresIdempotencyStore"/>.
/// </summary>
public sealed class PostgresIdempotencyStoreOptions
{
    /// <summary>
    /// Gets or sets the schema that holds the idempotency table. It must be a lower-case PostgreSQL identifier.
    /// </summary>
    public string Schema { get; set; } = PostgresSupport.DefaultSchema;

    /// <summary>
    /// Gets or sets the options used to serialize stored results. Defaults to the Atya JSON conventions; supply a
    /// source-generated resolver here for trimming or AOT.
    /// </summary>
    public JsonSerializerOptions SerializerOptions { get; set; } = JsonSerializerConfiguration.Default;

    /// <summary>
    /// Gets or sets how long an expired entry is kept before <see cref="PostgresIdempotencyStore.PurgeExpiredAsync"/>
    /// deletes it, so a slow owner's late completion still lands.
    /// </summary>
    public TimeSpan PurgeGrace { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets or sets the service key of the <see cref="System.Data.Common.DbDataSource"/> to resolve in dependency
    /// injection, or <see langword="null"/> for the unkeyed registration.
    /// </summary>
    public object? DataSourceServiceKey { get; set; }
}
