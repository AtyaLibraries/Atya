// <copyright file="AtyaHttpClientOptions.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Text.Json;
using Atya.Diagnostics.Tracing.Correlation;
using Atya.Foundation.Results;

namespace Atya.Http.Client;

/// <summary>
/// Options for <see cref="AtyaHttpClient"/>.
/// </summary>
public sealed class AtyaHttpClientOptions
{
    private string _correlationIdHeaderName = CorrelationHeader.DefaultName;
    private Func<string?> _correlationIdAccessor = static () => null;
    private CorrelationIdPolicy _correlationPolicy = new();
    private int _maxResponseBodyBytes = 1_048_576;
    private int _maxProblemBodyBytes = 65_536;
    private int _maxJsonDepth = 32;

    /// <summary>
    /// Gets or sets the correlation id header name. Defaults to <see cref="CorrelationHeader.DefaultName"/>.
    /// If you rename it here, rename it on the server middleware as well.
    /// </summary>
    public string CorrelationIdHeaderName
    {
        get => _correlationIdHeaderName;
        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            _correlationIdHeaderName = value.Trim();
        }
    }

    /// <summary>
    /// Gets or sets a fallback accessor used when <see cref="CorrelationContext.Current"/> carries no id.
    /// </summary>
    public Func<string?> CorrelationIdAccessor
    {
        get => _correlationIdAccessor;
        set => _correlationIdAccessor = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Gets or sets the policy an outbound correlation id must satisfy. An invalid id is omitted.
    /// </summary>
    public CorrelationIdPolicy CorrelationPolicy
    {
        get => _correlationPolicy;
        set => _correlationPolicy = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Gets or sets the maximum number of bytes read from a success body. The default is 1 MiB.
    /// </summary>
    public int MaxResponseBodyBytes
    {
        get => _maxResponseBodyBytes;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxResponseBodyBytes = value;
        }
    }

    /// <summary>
    /// Gets or sets the maximum number of bytes read from an error (problem) body. The default is 64 KiB.
    /// </summary>
    public int MaxProblemBodyBytes
    {
        get => _maxProblemBodyBytes;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxProblemBodyBytes = value;
        }
    }

    /// <summary>
    /// Gets or sets the maximum JSON nesting depth accepted. The default is 32.
    /// </summary>
    public int MaxJsonDepth
    {
        get => _maxJsonDepth;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxJsonDepth = value;
        }
    }

    /// <summary>
    /// Gets or sets which parts of the request URI appear in <c>Error.Target</c> and logs. Query, user info and
    /// fragment are never included.
    /// </summary>
    public AtyaHttpErrorTarget ErrorTarget { get; set; } = AtyaHttpErrorTarget.OriginAndPath;

    /// <summary>
    /// Gets overrides applied on top of the built-in HTTP status to <see cref="ErrorKind"/> table.
    /// </summary>
    public IDictionary<int, ErrorKind> StatusKindOverrides { get; } = new Dictionary<int, ErrorKind>();

    /// <summary>
    /// Gets the serializer options. They are copied and frozen when the client is constructed.
    /// </summary>
    public JsonSerializerOptions JsonSerializerOptions { get; } = new(JsonSerializerDefaults.Web);
}
