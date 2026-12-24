namespace Atya.Governance.Testing.Diagnostics;

/// <summary>
/// Mutable test double for code that needs a correlation id.
/// </summary>
/// <remarks>
/// The correlation id policy and the ambient carrier are owned by <c>Atya.Diagnostics.Tracing</c> (<c>CorrelationIdPolicy</c>,
/// <c>CorrelationContext</c>). This fake deliberately takes no dependency on it, so it does not validate ids: use <see cref="AsAccessor"/>
/// to hand it to code that takes a <c>Func&lt;string?&gt;</c>, and <c>CorrelationContext.Push</c> when the code under test reads the ambient id.
/// </remarks>
public sealed class FakeCorrelationIdAccessor
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FakeCorrelationIdAccessor"/> class.
    /// </summary>
    public FakeCorrelationIdAccessor()
        : this("test-correlation-id")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="FakeCorrelationIdAccessor"/> class.
    /// </summary>
    /// <param name="correlationId">Initial correlation id.</param>
    public FakeCorrelationIdAccessor(string? correlationId)
    {
        CorrelationId = correlationId;
    }

    /// <summary>
    /// Gets the current correlation id.
    /// </summary>
    public string? CorrelationId { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a correlation id is available.
    /// </summary>
    public bool HasCorrelationId => !string.IsNullOrWhiteSpace(CorrelationId);

    /// <summary>
    /// Sets the current correlation id.
    /// </summary>
    /// <param name="correlationId">Correlation id to expose.</param>
    public void Set(string correlationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);

        CorrelationId = correlationId;
    }

    /// <summary>
    /// Clears the current correlation id.
    /// </summary>
    public void Clear()
    {
        CorrelationId = null;
    }

    /// <summary>
    /// Returns a delegate with the shape Atya packages take for reading the current correlation id
    /// (<c>Func&lt;string?&gt;</c>, for example <c>AtyaHttpClientOptions.CorrelationIdAccessor</c> and the Web.Middleware accessor), bound
    /// to this fake: it returns the id as it is when called, so later <see cref="Set"/> and <see cref="Clear"/> calls are visible.
    /// </summary>
    /// <returns>A delegate that returns the current correlation id, or <see langword="null"/>.</returns>
    public Func<string?> AsAccessor()
    {
        return () => CorrelationId;
    }
}
