// <copyright file="CorrelationPropagationHandler.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using Atya.Diagnostics.Tracing.Correlation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atya.Http.Client;

/// <summary>
/// Adds the correlation id header to outgoing requests. The id is read from <see cref="CorrelationContext.Current"/>
/// (fallback: <see cref="AtyaHttpClientOptions.CorrelationIdAccessor"/>), validated with the configured policy and
/// only added when the request does not already carry the header. Activity baggage is not used.
/// </summary>
public sealed class CorrelationPropagationHandler : DelegatingHandler
{
    private readonly AtyaHttpClientOptions _options;
    private readonly ILogger<CorrelationPropagationHandler> _logger;
    private int _invalidLogged;

    /// <summary>
    /// Initializes a new instance of the <see cref="CorrelationPropagationHandler"/> class.
    /// </summary>
    /// <param name="options">The client options.</param>
    /// <param name="logger">The logger.</param>
    public CorrelationPropagationHandler(IOptions<AtyaHttpClientOptions> options, ILogger<CorrelationPropagationHandler> logger)
    {
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var headerName = _options.CorrelationIdHeaderName;
        if (!request.Headers.Contains(headerName))
        {
            var id = CorrelationContext.Current ?? _options.CorrelationIdAccessor();
            if (!string.IsNullOrWhiteSpace(id))
            {
                if (_options.CorrelationPolicy.IsValid(id))
                {
                    _ = request.Headers.TryAddWithoutValidation(headerName, id);
                }
                else if (Interlocked.Exchange(ref _invalidLogged, 1) == 0)
                {
                    AtyaHttpClientLog.InvalidCorrelationId(_logger);
                }
            }
        }

        return base.SendAsync(request, cancellationToken);
    }
}
