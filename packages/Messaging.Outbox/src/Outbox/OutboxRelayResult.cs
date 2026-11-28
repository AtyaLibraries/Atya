namespace Atya.Messaging.Outbox;

/// <summary>
/// Describes the outcome of one outbox relay pass.
/// </summary>
public readonly struct OutboxRelayResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxRelayResult"/> struct.
    /// </summary>
    /// <param name="attemptedCount">The number of claimed messages.</param>
    /// <param name="publishedCount">The number of messages published successfully.</param>
    /// <param name="failedCount">The number of messages whose delivery failed (retryable or terminal).</param>
    /// <param name="terminalCount">The number of failed messages that will not be retried.</param>
    /// <param name="claimLostCount">The number of claimed messages left unprocessed because the claim was lost.</param>
    public OutboxRelayResult(
        int attemptedCount,
        int publishedCount,
        int failedCount,
        int terminalCount = 0,
        int claimLostCount = 0)
    {
        AttemptedCount = attemptedCount;
        PublishedCount = publishedCount;
        FailedCount = failedCount;
        TerminalCount = terminalCount;
        ClaimLostCount = claimLostCount;
    }

    /// <summary>
    /// Gets the number of claimed messages.
    /// </summary>
    public int AttemptedCount { get; }

    /// <summary>
    /// Gets the number of messages published successfully.
    /// </summary>
    public int PublishedCount { get; }

    /// <summary>
    /// Gets the number of messages whose delivery failed (retryable or terminal).
    /// </summary>
    public int FailedCount { get; }

    /// <summary>
    /// Gets the number of failed messages that will not be retried.
    /// </summary>
    public int TerminalCount { get; }

    /// <summary>
    /// Gets the number of claimed messages left unprocessed because the claim was lost.
    /// </summary>
    public int ClaimLostCount { get; }
}
