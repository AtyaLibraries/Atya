using Atya.Foundation.Guards;

namespace Atya.Messaging.Outbox;

/// <summary>
/// An opaque token that identifies one claim over a batch of outbox messages. It is unique per claim.
/// </summary>
public sealed record class OutboxClaimToken
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxClaimToken"/> class.
    /// </summary>
    /// <param name="value">The opaque token value.</param>
    public OutboxClaimToken(string value)
    {
        Value = Guard.AgainstNullOrWhiteSpace(value);
    }

    /// <summary>
    /// Gets the opaque token value.
    /// </summary>
    public string Value { get; }

    /// <inheritdoc />
    public override string ToString() => Value;
}

/// <summary>
/// A bounded, sanitized description of a delivery failure. It never contains a stack trace.
/// </summary>
public sealed record class OutboxFailure
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxFailure"/> class.
    /// </summary>
    /// <param name="errorType">The exception type name.</param>
    /// <param name="description">A bounded, redacted description.</param>
    /// <param name="handle">The handle under which the full exception was logged, if any.</param>
    public OutboxFailure(string errorType, string description, string? handle)
    {
        ErrorType = Guard.AgainstNullOrWhiteSpace(errorType);
        Description = Guard.AgainstNull(description);
        Handle = string.IsNullOrWhiteSpace(handle) ? null : handle;
    }

    /// <summary>
    /// Gets the exception type name.
    /// </summary>
    public string ErrorType { get; }

    /// <summary>
    /// Gets the bounded, redacted description.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Gets the handle under which the full exception was logged, if any.
    /// </summary>
    public string? Handle { get; }
}

/// <summary>
/// The outcome of a compare-and-set transition against a claim token.
/// </summary>
public enum OutboxTransition
{
    /// <summary>The token matched the current claim and the transition was applied.</summary>
    Applied = 0,

    /// <summary>The message exists but is no longer held by this claim (the lease lapsed and another claim took it, or it already finished).</summary>
    ClaimLost = 1,

    /// <summary>The message does not exist.</summary>
    NotFound = 2,
}

/// <summary>
/// The result of claiming a batch: one token, one lease expiry, and the claimed messages.
/// </summary>
public sealed record class OutboxClaim
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxClaim"/> class.
    /// </summary>
    /// <param name="token">The token that identifies the claim.</param>
    /// <param name="leaseExpiresAtUtc">The UTC instant at which the lease expires.</param>
    /// <param name="messages">The claimed messages. The list may be empty.</param>
    public OutboxClaim(OutboxClaimToken token, DateTimeOffset leaseExpiresAtUtc, IReadOnlyList<OutboxMessage> messages)
    {
        Token = Guard.AgainstNull(token);
        LeaseExpiresAtUtc = leaseExpiresAtUtc;
        Messages = Guard.AgainstNull(messages);
    }

    /// <summary>
    /// Gets the token that identifies the claim.
    /// </summary>
    public OutboxClaimToken Token { get; }

    /// <summary>
    /// Gets the UTC instant at which the lease expires.
    /// </summary>
    public DateTimeOffset LeaseExpiresAtUtc { get; }

    /// <summary>
    /// Gets the claimed messages.
    /// </summary>
    public IReadOnlyList<OutboxMessage> Messages { get; }
}
