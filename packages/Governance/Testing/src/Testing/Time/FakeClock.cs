namespace Atya.Governance.Testing.Time;

/// <summary>
/// Test clock with manually controlled time.
/// </summary>
/// <remarks>
/// Obsolete. <c>FakeClock</c> targets the retired <c>IClock</c> contract and implements no production contract. Atya packages take a
/// <see cref="TimeProvider"/>, so use <c>Microsoft.Extensions.Time.Testing.FakeTimeProvider</c>
/// (package <c>Microsoft.Extensions.TimeProvider.Testing</c>): <c>new FakeTimeProvider(start)</c>, <c>SetUtcNow(...)</c>,
/// <c>Advance(...)</c>, <c>GetUtcNow()</c>. It is removed in 2.0.
/// </remarks>
[Obsolete("FakeClock is removed in 2.0. Use Microsoft.Extensions.Time.Testing.FakeTimeProvider (package Microsoft.Extensions.TimeProvider.Testing), which implements TimeProvider as Atya packages expect.")]
public sealed class FakeClock
{
    private DateTimeOffset _utcNow;

    /// <summary>
    /// Initializes a new instance of the <see cref="FakeClock"/> class at the Unix epoch.
    /// </summary>
    public FakeClock()
        : this(DateTimeOffset.UnixEpoch)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="FakeClock"/> class.
    /// </summary>
    /// <param name="utcNow">Initial UTC time.</param>
    public FakeClock(DateTimeOffset utcNow)
    {
        SetUtcNow(utcNow);
    }

    /// <summary>
    /// Gets the current fake UTC time.
    /// </summary>
    public DateTimeOffset UtcNow => _utcNow;

    /// <summary>
    /// Gets the current fake local time.
    /// </summary>
    public DateTimeOffset Now => _utcNow.ToLocalTime();

    /// <summary>
    /// Gets the current fake UTC date.
    /// </summary>
    public DateOnly Today => DateOnly.FromDateTime(_utcNow.UtcDateTime);

    /// <summary>
    /// Sets the current fake UTC time.
    /// </summary>
    /// <param name="utcNow">The new current time.</param>
    public void SetUtcNow(DateTimeOffset utcNow)
    {
        _utcNow = utcNow.ToUniversalTime();
    }

    /// <summary>
    /// Advances the current fake time.
    /// </summary>
    /// <param name="amount">Amount to advance.</param>
    public void Advance(TimeSpan amount)
    {
        if (amount < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Advance amount must not be negative.");
        }

        _utcNow = _utcNow.Add(amount);
    }

    /// <summary>
    /// Rewinds the current fake time.
    /// </summary>
    /// <param name="amount">Amount to rewind.</param>
    public void Rewind(TimeSpan amount)
    {
        if (amount < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Rewind amount must not be negative.");
        }

        _utcNow = _utcNow.Subtract(amount);
    }
}
