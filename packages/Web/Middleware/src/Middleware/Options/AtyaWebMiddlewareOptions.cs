// <copyright file="AtyaWebMiddlewareOptions.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using Atya.Diagnostics.Tracing.Correlation;
using Microsoft.AspNetCore.Http;

namespace Atya.Web.Middleware.Options;

/// <summary>
/// Options for <c>Atya.Web.Middleware</c>.
/// </summary>
public sealed class AtyaWebMiddlewareOptions
{
    private string _correlationIdHeaderName = CorrelationHeader.DefaultName;
    private CorrelationIdPolicy _correlationPolicy = new();
    private Func<HttpContext, bool> _acceptInboundCorrelationId = static _ => true;

    /// <summary>
    /// Gets or sets the correlation id header name. Defaults to <see cref="CorrelationHeader.DefaultName"/>.
    /// If you rename it here, rename it on the HTTP client as well.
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
    /// Gets or sets the policy that accepts or rejects inbound correlation ids.
    /// </summary>
    public CorrelationIdPolicy CorrelationPolicy
    {
        get => _correlationPolicy;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _correlationPolicy = value;
        }
    }

    /// <summary>
    /// Gets or sets a predicate deciding whether the inbound correlation header of a request is considered at all
    /// (a trusted-proxy hook). When it returns <see langword="false"/> a new id is generated.
    /// </summary>
    public Func<HttpContext, bool> AcceptInboundCorrelationId
    {
        get => _acceptInboundCorrelationId;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _acceptInboundCorrelationId = value;
        }
    }
}
