// <copyright file="ServiceCollectionExtensions.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using Atya.Errors.ProblemDetails.Extensions;
using Atya.Errors.ProblemDetails.Options;
using Atya.Foundation.Guards;
using Atya.Web.Middleware.Internal;
using Atya.Web.Middleware.Options;
using Microsoft.Extensions.DependencyInjection;

namespace Atya.Web.Middleware.Extensions;

/// <summary>
/// Service collection extensions for Atya web middleware.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the HTTP-edge services for Atya correlation, exception, and Result ProblemDetails mapping.
    /// </summary>
    /// <param name="services">The service collection to add registrations to.</param>
    /// <param name="configureMiddleware">An optional callback for customizing web middleware options.</param>
    /// <param name="configureProblemDetails">An optional callback for customizing ProblemDetails options.</param>
    /// <returns>The same service collection instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddAtyaWebMiddleware(
        this IServiceCollection services,
        Action<AtyaWebMiddlewareOptions>? configureMiddleware = null,
        Action<AtyaProblemDetailsOptions>? configureProblemDetails = null)
    {
        Guard.AgainstNull(services);

        services.AddOptions<AtyaWebMiddlewareOptions>();
        if (configureMiddleware is not null)
        {
            services.Configure(configureMiddleware);
        }

        if (configureProblemDetails is not null)
        {
            services.Configure(configureProblemDetails);
        }

        if (services.Any(static descriptor => descriptor.ServiceType == typeof(AtyaWebMiddlewareMarker)))
        {
            return services;
        }

        services.AddSingleton<AtyaWebMiddlewareMarker>();
        services.AddAtyaProblemDetails();

        // PostConfigure runs after every consumer Configure, so a consumer accessor becomes the fallback
        // instead of overwriting (or being overwritten by) the correlation wiring.
        services.PostConfigure<AtyaProblemDetailsOptions>(options =>
        {
            var fallbackAccessor = options.CorrelationIdAccessor;
            options.CorrelationIdAccessor = httpContext =>
                AtyaCorrelationIdAccessor.GetCorrelationId(httpContext) ?? fallbackAccessor(httpContext);
        });

        return services;
    }
}
