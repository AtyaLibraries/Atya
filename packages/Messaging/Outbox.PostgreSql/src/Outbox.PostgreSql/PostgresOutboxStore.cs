using System.Data;
using System.Data.Common;
using System.Text.Json;
using Atya.Data.PostgreSql.Internal;
using Atya.Foundation.Guards;

namespace Atya.Messaging.Outbox.PostgreSql;

/// <summary>
/// A durable <see cref="IOutboxStore"/> over PostgreSQL. Every state transition is one statement, so rows are claimed
/// by exactly one relay at a time and acknowledgements are compare-and-set on the claim token.
/// </summary>
public sealed class PostgresOutboxStore : IOutboxStore
{
    private const string Columns =
        "id, contract_name, schema_version, payload, message_id, correlation_id, headers, occurred_at, status, attempt_count, " +
        "next_attempt_at, published_at, last_attempt_at, last_failure_type, last_failure_description, last_failure_handle, " +
        "claim_owner, claim_token, claim_lease_expires_at";

    private readonly DbDataSource _dataSource;
    private readonly TimeProvider _timeProvider;
    private readonly bool _requireTransaction;
    private readonly Func<DbTransaction?>? _currentTransaction;
    private readonly string _table;

    /// <summary>
    /// Initializes a new instance of the <see cref="PostgresOutboxStore"/> class.
    /// </summary>
    /// <param name="dataSource">The data source that opens connections.</param>
    /// <param name="timeProvider">The clock; time is always sent to SQL as a parameter, never read from the database.</param>
    /// <param name="options">The options.</param>
    /// <param name="currentTransaction">Resolves the caller's current transaction, or <see langword="null"/>.</param>
    public PostgresOutboxStore(
        DbDataSource dataSource,
        TimeProvider timeProvider,
        PostgresOutboxStoreOptions options,
        Func<DbTransaction?>? currentTransaction = null)
    {
        _dataSource = Guard.AgainstNull(dataSource);
        _timeProvider = Guard.AgainstNull(timeProvider);
        Guard.AgainstNull(options);
        _table = PostgresSupport.Quote(options.Schema) + ".outbox_messages";
        _requireTransaction = options.RequireTransaction;
        _currentTransaction = currentTransaction;
    }

    /// <inheritdoc />
    public bool IsEphemeral => false;

    /// <inheritdoc />
    public async ValueTask AddAsync(OutboxMessage message, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstNull(message);

        DbTransaction? transaction = _currentTransaction?.Invoke();
        if (transaction is null && _requireTransaction)
        {
            throw new InvalidOperationException(
                "The outbox insert must run inside the caller's transaction. Begin a transaction before publishing, or set RequireTransaction to false.");
        }

        string sql =
            "INSERT INTO " + _table + " (" + Columns + ") VALUES " +
            "($1, $2, $3, $4, $5, $6, $7::jsonb, $8, $9, $10, $11, $12, $13, $14, $15, $16, $17, $18, $19)";

        await using DbCommand command = CreateCommand(transaction, sql);
        PostgresSupport.Add(command, DbType.String, message.Id);
        PostgresSupport.Add(command, DbType.String, message.ContractName);
        PostgresSupport.Add(command, DbType.Int32, message.SchemaVersion);
        PostgresSupport.Add(command, DbType.String, message.Payload);
        PostgresSupport.Add(command, DbType.String, message.MessageId);
        PostgresSupport.Add(command, DbType.String, message.CorrelationId);
        PostgresSupport.Add(command, DbType.String, JsonSerializer.Serialize(message.Headers));
        PostgresSupport.Add(command, DbType.DateTimeOffset, message.OccurredAt);
        PostgresSupport.Add(command, DbType.Int16, (short)message.Status);
        PostgresSupport.Add(command, DbType.Int32, message.AttemptCount);
        PostgresSupport.Add(command, DbType.DateTimeOffset, message.NextAttemptAt);
        PostgresSupport.Add(command, DbType.DateTimeOffset, message.PublishedAt);
        PostgresSupport.Add(command, DbType.DateTimeOffset, message.LastAttemptAt);
        PostgresSupport.Add(command, DbType.String, message.LastFailure?.ErrorType);
        PostgresSupport.Add(command, DbType.String, message.LastFailure?.Description);
        PostgresSupport.Add(command, DbType.String, message.LastFailure?.Handle);
        PostgresSupport.Add(command, DbType.String, message.ClaimOwner);
        PostgresSupport.Add(command, DbType.String, message.ClaimToken?.Value);
        PostgresSupport.Add(command, DbType.DateTimeOffset, message.ClaimLeaseExpiresAt);

        try
        {
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbException exception) when (PostgresSupport.IsUniqueViolation(exception))
        {
            throw new ArgumentException($"Outbox message '{message.Id}' already exists.", nameof(message), exception);
        }
    }

    /// <inheritdoc />
    public async ValueTask<OutboxClaim> ClaimAsync(
        int maxCount,
        TimeSpan lease,
        string owner,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstZeroOrNegative(maxCount);
        Guard.AgainstNullOrWhiteSpace(owner);
        ValidatePositive(lease, nameof(lease));

        DateTimeOffset now = _timeProvider.GetUtcNow();
        DateTimeOffset expiresAt = now + lease;
        var token = new OutboxClaimToken(Guid.NewGuid().ToString("N"));

        string sql =
            "WITH candidates AS (SELECT id FROM " + _table + " " +
            "WHERE status IN (0, 3) AND ((status = 0 AND next_attempt_at <= $1) OR (status = 3 AND claim_lease_expires_at <= $1)) " +
            "ORDER BY next_attempt_at, occurred_at, id LIMIT $2 FOR UPDATE SKIP LOCKED) " +
            "UPDATE " + _table + " m SET status = 3, claim_owner = $3, claim_token = $4, claim_lease_expires_at = $5 " +
            "FROM candidates c WHERE m.id = c.id " +
            "RETURNING m.id, m.contract_name, m.schema_version, m.payload, m.message_id, m.correlation_id, m.headers, m.occurred_at, m.status, " +
            "m.attempt_count, m.next_attempt_at, m.published_at, m.last_attempt_at, m.last_failure_type, m.last_failure_description, " +
            "m.last_failure_handle, m.claim_owner, m.claim_token, m.claim_lease_expires_at";

        var messages = new List<OutboxMessage>();
        await using (DbCommand command = _dataSource.CreateCommand(sql))
        {
            PostgresSupport.Add(command, DbType.DateTimeOffset, now);
            PostgresSupport.Add(command, DbType.Int32, maxCount);
            PostgresSupport.Add(command, DbType.String, owner);
            PostgresSupport.Add(command, DbType.String, token.Value);
            PostgresSupport.Add(command, DbType.DateTimeOffset, expiresAt);

            await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                messages.Add(Map(reader));
            }
        }

        // RETURNING order is not guaranteed; match the in-memory claim order.
        messages.Sort(static (left, right) =>
        {
            int byNext = left.NextAttemptAt.CompareTo(right.NextAttemptAt);
            if (byNext != 0)
            {
                return byNext;
            }

            int byOccurred = left.OccurredAt.CompareTo(right.OccurredAt);
            return byOccurred != 0 ? byOccurred : string.CompareOrdinal(left.Id, right.Id);
        });

        return new OutboxClaim(token, expiresAt, messages);
    }

    /// <inheritdoc />
    public async ValueTask<OutboxTransition> RenewAsync(
        OutboxClaimToken token,
        TimeSpan extension,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstNull(token);
        ValidatePositive(extension, nameof(extension));

        DateTimeOffset expiresAt = _timeProvider.GetUtcNow() + extension;
        await using DbCommand command = _dataSource.CreateCommand(
            "UPDATE " + _table + " SET claim_lease_expires_at = $2 WHERE status = 3 AND claim_token = $1");
        PostgresSupport.Add(command, DbType.String, token.Value);
        PostgresSupport.Add(command, DbType.DateTimeOffset, expiresAt);

        int rows = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return rows > 0 ? OutboxTransition.Applied : OutboxTransition.ClaimLost;
    }

    /// <inheritdoc />
    public async ValueTask<OutboxTransition> MarkPublishedAsync(
        OutboxClaimToken token,
        string id,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstNull(token);
        Guard.AgainstNullOrWhiteSpace(id);

        string sql =
            "WITH u AS (UPDATE " + _table + " SET status = 1, published_at = $3, last_attempt_at = $3, attempt_count = attempt_count + 1, " +
            "last_failure_type = NULL, last_failure_description = NULL, last_failure_handle = NULL, " +
            "claim_owner = NULL, claim_token = NULL, claim_lease_expires_at = NULL " +
            "WHERE id = $1 AND status = 3 AND claim_token = $2 RETURNING 1) " +
            "SELECT EXISTS (SELECT 1 FROM u) AS applied, EXISTS (SELECT 1 FROM " + _table + " WHERE id = $1) AS found";

        await using DbCommand command = _dataSource.CreateCommand(sql);
        PostgresSupport.Add(command, DbType.String, id);
        PostgresSupport.Add(command, DbType.String, token.Value);
        PostgresSupport.Add(command, DbType.DateTimeOffset, _timeProvider.GetUtcNow());
        return await ReadTransitionAsync(command, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<OutboxTransition> MarkFailedAsync(
        OutboxClaimToken token,
        string id,
        OutboxFailure failure,
        DateTimeOffset? nextAttemptAt,
        bool terminal,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstNull(token);
        Guard.AgainstNullOrWhiteSpace(id);
        Guard.AgainstNull(failure);
        if (!terminal && nextAttemptAt is null)
        {
            throw new ArgumentNullException(nameof(nextAttemptAt), "A retryable failure needs the next attempt time.");
        }

        string sql =
            "WITH u AS (UPDATE " + _table + " SET status = CASE WHEN $4 THEN 2 ELSE 0 END, attempt_count = attempt_count + 1, " +
            "next_attempt_at = COALESCE($5, next_attempt_at), last_attempt_at = $3, " +
            "last_failure_type = $6, last_failure_description = $7, last_failure_handle = $8, " +
            "claim_owner = NULL, claim_token = NULL, claim_lease_expires_at = NULL " +
            "WHERE id = $1 AND status = 3 AND claim_token = $2 RETURNING 1) " +
            "SELECT EXISTS (SELECT 1 FROM u) AS applied, EXISTS (SELECT 1 FROM " + _table + " WHERE id = $1) AS found";

        await using DbCommand command = _dataSource.CreateCommand(sql);
        PostgresSupport.Add(command, DbType.String, id);
        PostgresSupport.Add(command, DbType.String, token.Value);
        PostgresSupport.Add(command, DbType.DateTimeOffset, _timeProvider.GetUtcNow());
        PostgresSupport.Add(command, DbType.Boolean, terminal);
        PostgresSupport.Add(command, DbType.DateTimeOffset, nextAttemptAt);
        PostgresSupport.Add(command, DbType.String, failure.ErrorType);
        PostgresSupport.Add(command, DbType.String, failure.Description);
        PostgresSupport.Add(command, DbType.String, failure.Handle);
        return await ReadTransitionAsync(command, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Deletes published rows older than the retention, and failed rows only when a failed retention is set. The store
    /// has no timer: call this from a periodic job.
    /// </summary>
    /// <param name="purge">The retention rules.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of rows deleted.</returns>
    public async ValueTask<int> PurgeAsync(PostgresOutboxPurge purge, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstNull(purge);
        Guard.AgainstZeroOrNegative(purge.BatchSize);
        if (purge.PublishedRetention < TimeSpan.Zero || purge.FailedRetention < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(purge), "Retention must not be negative.");
        }

        DateTimeOffset now = _timeProvider.GetUtcNow();
        int deleted = await DeleteBatchesAsync(1, "published_at", now - purge.PublishedRetention, purge.BatchSize, cancellationToken)
            .ConfigureAwait(false);
        if (purge.FailedRetention is { } failedRetention)
        {
            deleted += await DeleteBatchesAsync(2, "last_attempt_at", now - failedRetention, purge.BatchSize, cancellationToken)
                .ConfigureAwait(false);
        }

        return deleted;
    }

    private static void ValidatePositive(TimeSpan value, string name)
    {
        if (value <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(name, value, "The value must be greater than zero.");
        }
    }

    private static async Task<OutboxTransition> ReadTransitionAsync(DbCommand command, CancellationToken cancellationToken)
    {
        await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reader.GetBoolean(0))
        {
            return OutboxTransition.Applied;
        }

        return reader.GetBoolean(1) ? OutboxTransition.ClaimLost : OutboxTransition.NotFound;
    }

    private static OutboxMessage Map(DbDataReader reader)
    {
        string? failureType = reader.IsDBNull(13) ? null : reader.GetString(13);
        OutboxFailure? failure = failureType is null
            ? null
            : new OutboxFailure(failureType, reader.IsDBNull(14) ? string.Empty : reader.GetString(14), reader.IsDBNull(15) ? null : reader.GetString(15));
        Dictionary<string, string>? headers = JsonSerializer.Deserialize<Dictionary<string, string>>(reader.GetString(6));

        return new OutboxMessage(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetInt32(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.IsDBNull(5) ? null : reader.GetString(5),
            headers,
            reader.GetFieldValue<DateTimeOffset>(7),
            (OutboxMessageStatus)reader.GetInt16(8),
            reader.GetInt32(9),
            reader.GetFieldValue<DateTimeOffset>(10),
            reader.IsDBNull(11) ? null : reader.GetFieldValue<DateTimeOffset>(11),
            reader.IsDBNull(12) ? null : reader.GetFieldValue<DateTimeOffset>(12),
            failure,
            reader.IsDBNull(16) ? null : reader.GetString(16),
            reader.IsDBNull(17) ? null : new OutboxClaimToken(reader.GetString(17)),
            reader.IsDBNull(18) ? null : reader.GetFieldValue<DateTimeOffset>(18));
    }

    private DbCommand CreateCommand(DbTransaction? transaction, string sql)
    {
        if (transaction is null)
        {
            return _dataSource.CreateCommand(sql);
        }

        DbCommand command = transaction.Connection!.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        return command;
    }

    private async Task<int> DeleteBatchesAsync(
        short status,
        string column,
        DateTimeOffset cutoff,
        int batchSize,
        CancellationToken cancellationToken)
    {
        string sql =
            "DELETE FROM " + _table + " WHERE id IN (SELECT id FROM " + _table +
            " WHERE status = " + PostgresSupport.Format(status) + " AND " + column + " <= $1 LIMIT $2 FOR UPDATE SKIP LOCKED)";

        int total = 0;
        while (true)
        {
            await using DbCommand command = _dataSource.CreateCommand(sql);
            PostgresSupport.Add(command, DbType.DateTimeOffset, cutoff);
            PostgresSupport.Add(command, DbType.Int32, batchSize);
            int rows = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            total += rows;
            if (rows < batchSize)
            {
                return total;
            }
        }
    }
}
