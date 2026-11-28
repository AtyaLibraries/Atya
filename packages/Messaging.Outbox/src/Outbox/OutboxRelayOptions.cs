namespace Atya.Messaging.Outbox;

/// <summary>
/// Configures retry backoff. The delay after the n-th failed attempt is
/// <c>min(Max, Initial * Factor^(n-1))</c> adjusted by up to <see cref="JitterFactor"/>.
/// </summary>
public sealed class OutboxBackoffOptions
{
    /// <summary>
    /// Gets or sets the delay after the first failure. Must be greater than zero. Defaults to 5 seconds.
    /// </summary>
    public TimeSpan Initial { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets or sets the longest delay. Must not be smaller than <see cref="Initial"/>. Defaults to 15 minutes.
    /// </summary>
    public TimeSpan Max { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Gets or sets the growth factor per attempt. Must be at least 1. Defaults to 2.
    /// </summary>
    public double Factor { get; set; } = 2;

    /// <summary>
    /// Gets or sets the jitter, from 0 to 1, as a fraction of the delay. Defaults to 0.2. Tests set it to 0 for determinism.
    /// </summary>
    public double JitterFactor { get; set; } = 0.2;
}

/// <summary>
/// Configures <see cref="OutboxRelay"/>.
/// </summary>
public sealed class OutboxRelayOptions
{
    /// <summary>
    /// Gets or sets the number of failed attempts after which a message is terminal. Defaults to 5.
    /// </summary>
    public int MaxAttempts { get; set; } = 5;

    /// <summary>
    /// Gets or sets how long a claim holds its messages. The relay renews when less than half remains. Defaults to 2 minutes.
    /// </summary>
    public TimeSpan ClaimLease { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Gets or sets the number of messages claimed per pass. Defaults to 100.
    /// </summary>
    public int BatchSize { get; set; } = 100;

    /// <summary>
    /// Gets or sets a name for this relay, recorded on claims. Defaults to a unique name per options instance.
    /// </summary>
    public string Owner { get; set; } = "relay-" + Guid.NewGuid().ToString("N");

    /// <summary>
    /// Gets the retry backoff.
    /// </summary>
    public OutboxBackoffOptions Backoff { get; } = new();

    /// <summary>
    /// Gets or sets the longest persisted failure description, in characters. Defaults to 512.
    /// </summary>
    public int MaxFailureLength { get; set; } = 512;

    /// <summary>
    /// Gets or sets a callback that describes a delivery failure. By default only the exception type name is persisted.
    /// A description returned here is redacted and truncated to <see cref="MaxFailureLength"/> before it is stored. The
    /// full exception is always logged under the failure handle.
    /// </summary>
    public Func<Exception, OutboxFailure>? DescribeFailure { get; set; }
}
