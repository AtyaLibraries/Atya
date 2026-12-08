using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Atya.Application.Idempotency.PostgreSql.Internal;
using Atya.Data.PostgreSql.Internal;
using Atya.Foundation.Guards;
using Atya.Foundation.Results;

namespace Atya.Application.Idempotency.PostgreSql;

/// <summary>
/// A durable <see cref="IIdempotencyStore"/> over PostgreSQL. Begin is one atomic statement, and every transition is a
/// compare-and-set on the key and its fence, so exactly one caller owns a key at a time.
/// </summary>
public sealed class PostgresIdempotencyStore : IIdempotencyStore
{
    private const int MaxBeginAttempts = 3;

    private readonly DbDataSource _dataSource;
    private readonly TimeProvider _timeProvider;
    private readonly PostgresIdempotencyStoreOptions _options;
    private readonly string _table;

    /// <summary>
    /// Initializes a new instance of the <see cref="PostgresIdempotencyStore"/> class.
    /// </summary>
    /// <param name="dataSource">The data source that opens connections.</param>
    /// <param name="timeProvider">The clock; time is always sent to SQL as a parameter, never read from the database.</param>
    /// <param name="options">The options.</param>
    public PostgresIdempotencyStore(DbDataSource dataSource, TimeProvider timeProvider, PostgresIdempotencyStoreOptions options)
    {
        _dataSource = Guard.AgainstNull(dataSource);
        _timeProvider = Guard.AgainstNull(timeProvider);
        _options = Guard.AgainstNull(options);
        Guard.AgainstNull(options.SerializerOptions);
        if (options.PurgeGrace < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "PurgeGrace must not be negative.");
        }

        _table = PostgresSupport.Quote(options.Schema) + ".idempotency_entries";
    }

    /// <inheritdoc />
    public bool IsEphemeral => false;

    /// <inheritdoc />
    public async ValueTask<IdempotencyBeginResult<TValue>> TryBeginAsync<TValue>(
        IdempotencyKey key,
        TimeSpan executionLease,
        string? requestFingerprint,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidatePositive(executionLease, nameof(executionLease));

        byte[] keyHash = HashKey(key);
        for (int attempt = 0; attempt < MaxBeginAttempts; attempt++)
        {
            DateTimeOffset now = _timeProvider.GetUtcNow();
            DateTimeOffset expiresAt = now + executionLease;
            string fence = Guid.NewGuid().ToString("N");

            if (await TryInsertAsync(keyHash, key, fence, requestFingerprint, now, expiresAt, cancellationToken).ConfigureAwait(false))
            {
                return IdempotencyBeginResult.Begun<TValue>(new IdempotencyExecution(key, new IdempotencyFence(fence), expiresAt));
            }

            IdempotencyBeginResult<TValue>? existing = await ReadExistingAsync<TValue>(keyHash, key, requestFingerprint, now, cancellationToken)
                .ConfigureAwait(false);
            if (existing is not null)
            {
                return existing;
            }
        }

        throw new InvalidOperationException("The idempotency entry kept changing while it was being claimed; retry the operation.");
    }

    /// <inheritdoc />
    public async ValueTask<IdempotencyTransition> CompleteAsync<TValue>(
        IdempotencyExecution execution,
        Result<TValue> result,
        TimeSpan replayTimeToLive,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstNull(execution);
        Guard.AgainstNull(result);
        ValidatePositive(replayTimeToLive, nameof(replayTimeToLive));

        DateTimeOffset now = _timeProvider.GetUtcNow();
        string envelope = ResultEnvelope.Write(result, _options.SerializerOptions);
        string sql = Transition(
            "SET status = 1, value_type = $3, result = $4::jsonb, completed_at = $5, expires_at = $6");

        await using DbCommand command = _dataSource.CreateCommand(sql);
        AddKeyAndFence(command, execution);
        PostgresSupport.Add(command, DbType.String, ValueTypeName.Of(typeof(TValue)));
        PostgresSupport.Add(command, DbType.String, envelope);
        PostgresSupport.Add(command, DbType.DateTimeOffset, now);
        PostgresSupport.Add(command, DbType.DateTimeOffset, now + replayTimeToLive);
        return await ReadTransitionAsync(command, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<IdempotencyTransition> RenewAsync(
        IdempotencyExecution execution,
        TimeSpan extension,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstNull(execution);
        ValidatePositive(extension, nameof(extension));

        await using DbCommand command = _dataSource.CreateCommand(Transition("SET expires_at = $3"));
        AddKeyAndFence(command, execution);
        PostgresSupport.Add(command, DbType.DateTimeOffset, _timeProvider.GetUtcNow() + extension);
        return await ReadTransitionAsync(command, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<IdempotencyTransition> AbandonAsync(
        IdempotencyExecution execution,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstNull(execution);

        string sql =
            "WITH u AS (DELETE FROM " + _table + " WHERE key_hash = $1 AND fence = $2 AND status = 0 RETURNING 1) " +
            "SELECT EXISTS (SELECT 1 FROM u) AS applied, EXISTS (SELECT 1 FROM " + _table + " WHERE key_hash = $1) AS found";
        await using DbCommand command = _dataSource.CreateCommand(sql);
        AddKeyAndFence(command, execution);
        return await ReadTransitionAsync(command, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Deletes entries that expired more than <see cref="PostgresIdempotencyStoreOptions.PurgeGrace"/> ago. The store
    /// has no timer: call this from a periodic job.
    /// </summary>
    /// <param name="batchSize">The maximum number of rows deleted per statement.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of rows deleted.</returns>
    public async ValueTask<int> PurgeExpiredAsync(int batchSize = 1000, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstZeroOrNegative(batchSize);

        DateTimeOffset cutoff = _timeProvider.GetUtcNow() - _options.PurgeGrace;
        string sql =
            "DELETE FROM " + _table + " WHERE key_hash IN (SELECT key_hash FROM " + _table +
            " WHERE expires_at <= $1 LIMIT $2 FOR UPDATE SKIP LOCKED)";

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

    private static void ValidatePositive(TimeSpan value, string name)
    {
        if (value <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(name, value, "The value must be greater than zero.");
        }
    }

    private static byte[] HashKey(IdempotencyKey key) => SHA256.HashData(Encoding.UTF8.GetBytes(key.Value));

    private static void AddKeyAndFence(DbCommand command, IdempotencyExecution execution)
    {
        PostgresSupport.Add(command, DbType.Binary, HashKey(execution.Key));
        PostgresSupport.Add(command, DbType.String, execution.Fence.Value);
    }

    private static async Task<IdempotencyTransition> ReadTransitionAsync(DbCommand command, CancellationToken cancellationToken)
    {
        await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reader.GetBoolean(0))
        {
            return IdempotencyTransition.Applied;
        }

        return reader.GetBoolean(1) ? IdempotencyTransition.Superseded : IdempotencyTransition.NotFound;
    }

    private string Transition(string set) =>
        "WITH u AS (UPDATE " + _table + " " + set + " WHERE key_hash = $1 AND fence = $2 AND status = 0 RETURNING 1) " +
        "SELECT EXISTS (SELECT 1 FROM u) AS applied, EXISTS (SELECT 1 FROM " + _table + " WHERE key_hash = $1) AS found";

    private async Task<bool> TryInsertAsync(
        byte[] keyHash,
        IdempotencyKey key,
        string fence,
        string? requestFingerprint,
        DateTimeOffset now,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        string sql =
            "INSERT INTO " + _table + " AS e (key_hash, key, fence, status, request_fingerprint, begun_at, expires_at) " +
            "VALUES ($1, $2, $3, 0, $4, $5, $6) " +
            "ON CONFLICT (key_hash) DO UPDATE SET key = EXCLUDED.key, fence = EXCLUDED.fence, status = 0, " +
            "request_fingerprint = EXCLUDED.request_fingerprint, value_type = NULL, result = NULL, completed_at = NULL, " +
            "begun_at = EXCLUDED.begun_at, expires_at = EXCLUDED.expires_at WHERE e.expires_at <= $5 " +
            "RETURNING fence";

        await using DbCommand command = _dataSource.CreateCommand(sql);
        PostgresSupport.Add(command, DbType.Binary, keyHash);
        PostgresSupport.Add(command, DbType.String, key.Value);
        PostgresSupport.Add(command, DbType.String, fence);
        PostgresSupport.Add(command, DbType.String, requestFingerprint);
        PostgresSupport.Add(command, DbType.DateTimeOffset, now);
        PostgresSupport.Add(command, DbType.DateTimeOffset, expiresAt);

        await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            && string.Equals(reader.GetString(0), fence, StringComparison.Ordinal);
    }

    private async Task<IdempotencyBeginResult<TValue>?> ReadExistingAsync<TValue>(
        byte[] keyHash,
        IdempotencyKey key,
        string? requestFingerprint,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        string sql =
            "SELECT key, status, request_fingerprint, value_type, result::text, completed_at, expires_at FROM " + _table +
            " WHERE key_hash = $1";

        string storedKey;
        short status;
        string? fingerprint;
        string? valueType;
        string? resultJson;
        DateTimeOffset? completedAt;
        DateTimeOffset entryExpiresAt;

        await using (DbCommand command = _dataSource.CreateCommand(sql))
        {
            PostgresSupport.Add(command, DbType.Binary, keyHash);
            await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            storedKey = reader.GetString(0);
            status = reader.GetInt16(1);
            fingerprint = reader.IsDBNull(2) ? null : reader.GetString(2);
            valueType = reader.IsDBNull(3) ? null : reader.GetString(3);
            resultJson = reader.IsDBNull(4) ? null : reader.GetString(4);
            completedAt = reader.IsDBNull(5) ? null : reader.GetFieldValue<DateTimeOffset>(5);
            entryExpiresAt = reader.GetFieldValue<DateTimeOffset>(6);
        }

        if (!string.Equals(storedKey, key.Value, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Two different idempotency keys produced the same SHA-256 hash.");
        }

        if (entryExpiresAt <= now)
        {
            // Abandoned, purged or expired between the two statements: begin again.
            return null;
        }

        if (fingerprint is not null
            && requestFingerprint is not null
            && !string.Equals(fingerprint, requestFingerprint, StringComparison.Ordinal))
        {
            return IdempotencyBeginResult.PayloadMismatch<TValue>();
        }

        if (status == 0)
        {
            return IdempotencyBeginResult.InProgress<TValue>();
        }

        if (!string.Equals(valueType, ValueTypeName.Of(typeof(TValue)), StringComparison.Ordinal)
            || resultJson is null
            || !ResultEnvelope.TryRead(resultJson, _options.SerializerOptions, out Result<TValue>? stored)
            || stored is null)
        {
            return IdempotencyBeginResult.PayloadMismatch<TValue>();
        }

        return IdempotencyBeginResult.Completed(new IdempotencyReplay<TValue>(key, stored, completedAt!.Value, entryExpiresAt));
    }
}
