using System.Collections.ObjectModel;
using Atya.Foundation.Guards;

namespace Atya.Messaging.Outbox;

/// <summary>
/// Represents a message stored in the outbox. Instances are immutable; transitions return new instances.
/// </summary>
public sealed class OutboxMessage
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxMessage"/> class.
    /// </summary>
    /// <param name="id">The outbox row id.</param>
    /// <param name="contractName">The stable contract name registered in <see cref="OutboxContractRegistry"/>.</param>
    /// <param name="schemaVersion">The positive contract schema version.</param>
    /// <param name="payload">The serialized message payload.</param>
    /// <param name="messageId">The message id.</param>
    /// <param name="correlationId">The optional correlation id.</param>
    /// <param name="headers">Optional message headers.</param>
    /// <param name="occurredAt">The UTC instant the message was stored.</param>
    /// <param name="status">The lifecycle status.</param>
    /// <param name="attemptCount">The number of recorded delivery attempts.</param>
    /// <param name="nextAttemptAt">The UTC instant at which the message becomes eligible. Defaults to <paramref name="occurredAt"/>.</param>
    /// <param name="publishedAt">The UTC publication instant.</param>
    /// <param name="lastAttemptAt">The UTC instant of the last recorded attempt.</param>
    /// <param name="lastFailure">The last sanitized failure.</param>
    /// <param name="claimOwner">The claim owner, required when the status is Claimed.</param>
    /// <param name="claimToken">The claim token, required when the status is Claimed.</param>
    /// <param name="claimLeaseExpiresAt">The UTC lease expiry, required when the status is Claimed.</param>
    public OutboxMessage(
        string id,
        string contractName,
        int schemaVersion,
        string payload,
        string messageId,
        string? correlationId,
        IReadOnlyDictionary<string, string>? headers,
        DateTimeOffset occurredAt,
        OutboxMessageStatus status = OutboxMessageStatus.Pending,
        int attemptCount = 0,
        DateTimeOffset? nextAttemptAt = null,
        DateTimeOffset? publishedAt = null,
        DateTimeOffset? lastAttemptAt = null,
        OutboxFailure? lastFailure = null,
        string? claimOwner = null,
        OutboxClaimToken? claimToken = null,
        DateTimeOffset? claimLeaseExpiresAt = null)
    {
        Id = Guard.AgainstNullOrWhiteSpace(id);
        ContractName = Guard.AgainstNullOrWhiteSpace(contractName);
        SchemaVersion = Guard.AgainstZeroOrNegative(schemaVersion);
        Payload = Guard.AgainstNullOrWhiteSpace(payload);
        MessageId = Guard.AgainstNullOrWhiteSpace(messageId);
        CorrelationId = string.IsNullOrWhiteSpace(correlationId) ? null : correlationId;
        Headers = CopyHeaders(headers);
        OccurredAt = EnsureUtc(occurredAt, nameof(occurredAt));
        Status = status;
        AttemptCount = Guard.AgainstNegative(attemptCount);
        NextAttemptAt = EnsureUtc(nextAttemptAt ?? occurredAt, nameof(nextAttemptAt));
        PublishedAt = publishedAt is null ? null : EnsureUtc(publishedAt.Value, nameof(publishedAt));
        LastAttemptAt = lastAttemptAt is null ? null : EnsureUtc(lastAttemptAt.Value, nameof(lastAttemptAt));
        LastFailure = lastFailure;

        if (status == OutboxMessageStatus.Claimed)
        {
            ClaimOwner = Guard.AgainstNullOrWhiteSpace(claimOwner);
            ClaimToken = Guard.AgainstNull(claimToken);
            ClaimLeaseExpiresAt = EnsureUtc(
                claimLeaseExpiresAt ?? throw new ArgumentNullException(nameof(claimLeaseExpiresAt)),
                nameof(claimLeaseExpiresAt));
        }
    }

    /// <summary>
    /// Gets the outbox row id.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the stable contract name. Rows never store a CLR type name.
    /// </summary>
    public string ContractName { get; }

    /// <summary>
    /// Gets the contract schema version.
    /// </summary>
    public int SchemaVersion { get; }

    /// <summary>
    /// Gets the serialized payload.
    /// </summary>
    public string Payload { get; }

    /// <summary>
    /// Gets the message id.
    /// </summary>
    public string MessageId { get; }

    /// <summary>
    /// Gets the optional correlation id.
    /// </summary>
    public string? CorrelationId { get; }

    /// <summary>
    /// Gets the message headers.
    /// </summary>
    public IReadOnlyDictionary<string, string> Headers { get; }

    /// <summary>
    /// Gets the UTC instant the message was stored.
    /// </summary>
    public DateTimeOffset OccurredAt { get; }

    /// <summary>
    /// Gets the lifecycle status.
    /// </summary>
    public OutboxMessageStatus Status { get; }

    /// <summary>
    /// Gets the number of recorded delivery attempts.
    /// </summary>
    public int AttemptCount { get; }

    /// <summary>
    /// Gets the UTC instant at which a pending message becomes eligible for claiming.
    /// </summary>
    public DateTimeOffset NextAttemptAt { get; }

    /// <summary>
    /// Gets the UTC publication instant.
    /// </summary>
    public DateTimeOffset? PublishedAt { get; }

    /// <summary>
    /// Gets the UTC instant of the last recorded attempt.
    /// </summary>
    public DateTimeOffset? LastAttemptAt { get; }

    /// <summary>
    /// Gets the last sanitized failure. It carries a type, a bounded description and a log handle, never a stack trace.
    /// </summary>
    public OutboxFailure? LastFailure { get; }

    /// <summary>
    /// Gets the owner of the current claim.
    /// </summary>
    public string? ClaimOwner { get; }

    /// <summary>
    /// Gets the token of the current claim.
    /// </summary>
    public OutboxClaimToken? ClaimToken { get; }

    /// <summary>
    /// Gets the UTC expiry of the current claim lease.
    /// </summary>
    public DateTimeOffset? ClaimLeaseExpiresAt { get; }

    /// <summary>
    /// Returns a copy that is claimed by an owner until a lease expiry.
    /// </summary>
    /// <param name="token">The claim token.</param>
    /// <param name="owner">The claim owner.</param>
    /// <param name="leaseExpiresAt">The UTC lease expiry.</param>
    /// <returns>The claimed message.</returns>
    public OutboxMessage Claim(OutboxClaimToken token, string owner, DateTimeOffset leaseExpiresAt) =>
        Copy(OutboxMessageStatus.Claimed, AttemptCount, NextAttemptAt, PublishedAt, LastAttemptAt, LastFailure, owner, token, leaseExpiresAt);

    /// <summary>
    /// Returns a copy with a new lease expiry. The message must be claimed.
    /// </summary>
    /// <param name="leaseExpiresAt">The new UTC lease expiry.</param>
    /// <returns>The renewed message.</returns>
    public OutboxMessage Renew(DateTimeOffset leaseExpiresAt) =>
        Copy(OutboxMessageStatus.Claimed, AttemptCount, NextAttemptAt, PublishedAt, LastAttemptAt, LastFailure, ClaimOwner, ClaimToken, leaseExpiresAt);

    /// <summary>
    /// Returns a copy marked as published.
    /// </summary>
    /// <param name="publishedAt">The UTC publication instant.</param>
    /// <returns>The published message.</returns>
    public OutboxMessage MarkPublished(DateTimeOffset publishedAt) =>
        Copy(OutboxMessageStatus.Published, AttemptCount + 1, NextAttemptAt, publishedAt, publishedAt, null, null, null, null);

    /// <summary>
    /// Returns a copy that records a failed attempt, either rescheduled or terminal.
    /// </summary>
    /// <param name="attemptedAt">The UTC instant of the attempt.</param>
    /// <param name="failure">The sanitized failure.</param>
    /// <param name="nextAttemptAt">When the message becomes eligible again. Required unless <paramref name="terminal"/>.</param>
    /// <param name="terminal">Whether the message will never be retried.</param>
    /// <returns>The updated message.</returns>
    public OutboxMessage MarkFailed(
        DateTimeOffset attemptedAt,
        OutboxFailure failure,
        DateTimeOffset? nextAttemptAt,
        bool terminal = false)
    {
        Guard.AgainstNull(failure);
        if (!terminal && nextAttemptAt is null)
        {
            throw new ArgumentNullException(nameof(nextAttemptAt), "A retryable failure needs the next attempt time.");
        }

        return Copy(
            terminal ? OutboxMessageStatus.Failed : OutboxMessageStatus.Pending,
            AttemptCount + 1,
            nextAttemptAt ?? NextAttemptAt,
            null,
            attemptedAt,
            failure,
            null,
            null,
            null);
    }

    private static DateTimeOffset EnsureUtc(DateTimeOffset value, string paramName)
    {
        if (value.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("The value must use a UTC offset.", paramName);
        }

        return value;
    }

    private static ReadOnlyDictionary<string, string> CopyHeaders(IReadOnlyDictionary<string, string>? headers)
    {
        if (headers is null || headers.Count == 0)
        {
            return ReadOnlyDictionary<string, string>.Empty;
        }

        var copy = new Dictionary<string, string>(headers.Count, StringComparer.Ordinal);
        foreach (var (key, value) in headers)
        {
            copy.Add(Guard.AgainstNullOrWhiteSpace(key), Guard.AgainstNull(value));
        }

        return new ReadOnlyDictionary<string, string>(copy);
    }

    private OutboxMessage Copy(
        OutboxMessageStatus status,
        int attemptCount,
        DateTimeOffset nextAttemptAt,
        DateTimeOffset? publishedAt,
        DateTimeOffset? lastAttemptAt,
        OutboxFailure? lastFailure,
        string? claimOwner,
        OutboxClaimToken? claimToken,
        DateTimeOffset? claimLeaseExpiresAt) =>
        new(
            Id,
            ContractName,
            SchemaVersion,
            Payload,
            MessageId,
            CorrelationId,
            Headers,
            OccurredAt,
            status,
            attemptCount,
            nextAttemptAt,
            publishedAt,
            lastAttemptAt,
            lastFailure,
            claimOwner,
            claimToken,
            claimLeaseExpiresAt);
}
