namespace Atya.Messaging.Outbox;

/// <summary>
/// Persists outbox messages and arbitrates which relay may deliver them.
/// </summary>
/// <remarks>
/// A durable implementation must make <see cref="AddAsync"/> participate in the caller's ambient transaction so that a
/// message is stored atomically with the business change that produced it, and must make <see cref="ClaimAsync"/> a single
/// atomic selection-and-update. The <c>OutboxStoreConformanceTests</c> suite in the repository is the contract.
/// </remarks>
public interface IOutboxStore
{
    /// <summary>
    /// Gets a value indicating whether stored messages are lost when the process ends. Informational only.
    /// </summary>
    public bool IsEphemeral { get; }

    /// <summary>
    /// Adds a message.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    public ValueTask AddAsync(
        OutboxMessage message,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically claims up to <paramref name="maxCount"/> eligible messages under one fresh token. Eligible messages are
    /// Pending messages whose next-attempt time has passed and Claimed messages whose lease has expired.
    /// </summary>
    /// <param name="maxCount">The maximum number of messages to claim.</param>
    /// <param name="lease">How long the claim holds the messages.</param>
    /// <param name="owner">A name for the claiming relay.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The claim, possibly with no messages.</returns>
    public ValueTask<OutboxClaim> ClaimAsync(
        int maxCount,
        TimeSpan lease,
        string owner,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Extends the lease of the whole claim, counted from now.
    /// </summary>
    /// <param name="token">The claim token.</param>
    /// <param name="extension">The new lease length.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The transition outcome.</returns>
    public ValueTask<OutboxTransition> RenewAsync(
        OutboxClaimToken token,
        TimeSpan extension,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks a claimed message as published, if the token is still its current claim.
    /// </summary>
    /// <param name="token">The claim token.</param>
    /// <param name="id">The message row id.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The transition outcome.</returns>
    public ValueTask<OutboxTransition> MarkPublishedAsync(
        OutboxClaimToken token,
        string id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a failed attempt for a claimed message, if the token is still its current claim.
    /// </summary>
    /// <param name="token">The claim token.</param>
    /// <param name="id">The message row id.</param>
    /// <param name="failure">The sanitized failure.</param>
    /// <param name="nextAttemptAt">When the message becomes eligible again. Required unless <paramref name="terminal"/>.</param>
    /// <param name="terminal">Whether the message will never be retried.</param>
    /// <param name="cancellationToken">A token that can cancel the operation.</param>
    /// <returns>The transition outcome.</returns>
    public ValueTask<OutboxTransition> MarkFailedAsync(
        OutboxClaimToken token,
        string id,
        OutboxFailure failure,
        DateTimeOffset? nextAttemptAt,
        bool terminal,
        CancellationToken cancellationToken = default);
}
