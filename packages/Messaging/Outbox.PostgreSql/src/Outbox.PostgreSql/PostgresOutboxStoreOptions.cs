using Atya.Data.PostgreSql.Internal;

namespace Atya.Messaging.Outbox.PostgreSql;

/// <summary>
/// Options for <see cref="PostgresOutboxStore"/>.
/// </summary>
public sealed class PostgresOutboxStoreOptions
{
    /// <summary>
    /// Gets or sets the schema that holds the outbox table. It must be a lower-case PostgreSQL identifier.
    /// </summary>
    public string Schema { get; set; } = PostgresSupport.DefaultSchema;

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="PostgresOutboxStore.AddAsync"/> must run inside the caller's
    /// transaction. When <see langword="true"/> (the default) and no transaction is current, it throws instead of
    /// committing the outbox row separately from the caller's business data.
    /// </summary>
    public bool RequireTransaction { get; set; } = true;

    /// <summary>
    /// Gets or sets the service key of the <see cref="System.Data.Common.DbDataSource"/> to resolve in dependency
    /// injection, or <see langword="null"/> for the unkeyed registration.
    /// </summary>
    public object? DataSourceServiceKey { get; set; }
}
