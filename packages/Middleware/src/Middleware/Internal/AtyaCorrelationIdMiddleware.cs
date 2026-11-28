// <copyright file="AtyaCorrelationIdMiddleware.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using Atya.Diagnostics.Logging.Context;
using Atya.Diagnostics.Tracing.Correlation;
using Atya.Foundation.Guards;
using Atya.Web.Middleware.Correlation;
using Atya.Web.Middleware.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atya.Web.Middleware.Internal;

/// <summary>
/// Validates or generates the correlation id, exposes it on the request, response, log scope and
/// <see cref="CorrelationContext"/>.
/// </summary>
internal sealed class AtyaCorrelationIdMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IOptions<AtyaWebMiddlewareOptions> _options;
    private readonly ILogger<AtyaCorrelationIdMiddleware> _logger;

    public AtyaCorrelationIdMiddleware(
        RequestDelegate next,
        IOptions<AtyaWebMiddlewareOptions> options,
        ILogger<AtyaCorrelationIdMiddleware> logger)
    {
        _next = Guard.AgainstNull(next);
        _options = Guard.AgainstNull(options);
        _logger = Guard.AgainstNull(logger);
    }

    public async Task InvokeAsync(HttpContext httpContext)
    {
        Guard.AgainstNull(httpContext);

        var options = _options.Value;
        var headerName = options.CorrelationIdHeaderName;
        var correlationId = ResolveCorrelationId(httpContext, options, headerName);

        httpContext.Features.Set(new AtyaCorrelationIdFeature(correlationId));
        httpContext.Response.Headers[headerName] = correlationId;

        // UseExceptionHandler clears the response, which removes every header. OnStarting callbacks survive,
        // so the header is written again just before the response starts.
        httpContext.Response.OnStarting(
            static state =>
            {
                var (context, name, id) = ((HttpContext, string, string))state;
                context.Response.Headers[name] = id;
                return Task.CompletedTask;
            },
            (httpContext, headerName, correlationId));

        using var logScope = _logger.BeginCorrelationScope(correlationId);
        using var contextScope = CorrelationContext.Push(correlationId);

        await _next(httpContext).ConfigureAwait(false);
    }

    private static string ResolveCorrelationId(HttpContext httpContext, AtyaWebMiddlewareOptions options, string headerName)
    {
        if (options.AcceptInboundCorrelationId(httpContext))
        {
            var resolved = options.CorrelationPolicy.Resolve(httpContext.Request.Headers[headerName]);
            if (resolved is not null)
            {
                return resolved;
            }
        }

        return CorrelationIdPolicy.Generate();
    }
}
