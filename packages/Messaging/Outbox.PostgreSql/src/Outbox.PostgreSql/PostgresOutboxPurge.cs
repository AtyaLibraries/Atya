namespace Atya.Messaging.Outbox.PostgreSql;

/// <summary>
/// Retention rules for <see cref="PostgresOutboxStore.PurgeAsync"/>.
/// </summary>
/// <param name="PublishedRetention">How long published rows are kept, counted from <c>published_at</c>.</param>
/// <param name="FailedRetention">How long failed rows are kept, counted from <c>last_attempt_at</c>; <see langword="null"/> keeps them.</param>
/// <param name="BatchSize">The maximum number of rows deleted per statement.</param>
#pragma warning disable SA1313 // Positional record parameters define PascalCase public API properties.
public sealed record PostgresOutboxPurge(TimeSpan PublishedRetention, TimeSpan? FailedRetention = null, int BatchSize = 1000);
#pragma warning restore SA1313
