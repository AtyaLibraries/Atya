// <copyright file="ObservationServiceCollectionExtensions.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>
using Atya.Diagnostics.Metrics.Options;
using Atya.Diagnostics.Observation.Models;
using Atya.Diagnostics.Observation.Options;
using Atya.Diagnostics.Tracing.Options;
using Atya.Foundation.Guards;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Provides dependency injection extensions for registering the observation package.
/// </summary>
public static class ObservationServiceCollectionExtensions
{
    /// <summary>
    /// Registers observation services with the required service identity.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="serviceName">The logical service name used across diagnostics components.</param>
    /// <param name="serviceVersion">The optional service version used for telemetry identity.</param>
    /// <returns>The same <see cref="IServiceCollection" /> instance.</returns>
    public static IServiceCollection AddAtyaObservation(
        this IServiceCollection services,
        string serviceName,
        string? serviceVersion = null)
    {
        _ = Guard.AgainstNull(services);
        _ = Guard.AgainstNullOrWhiteSpace(serviceName);

        return services.AddAtyaObservation(options =>
        {
            options.ServiceName = serviceName;
            options.ServiceVersion = serviceVersion;
        });
    }

    /// <summary>
    /// Registers observation services and composes logging, tracing, and metrics packages.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">An optional delegate used to configure <see cref="ObservationOptions" />.</param>
    /// <returns>The same <see cref="IServiceCollection" /> instance.</returns>
    public static IServiceCollection AddAtyaObservation(
        this IServiceCollection services,
        Action<ObservationOptions>? configure = null)
    {
        _ = Guard.AgainstNull(services);

        // The callback runs exactly once per registration. Its result is the snapshot that the options pipeline
        // copies and that decides which child registrations are made, so a callback that is not pure (a counter, a
        // generated id) cannot make the identity, the options and the children disagree.
        var snapshot = new ObservationOptions();
        configure?.Invoke(snapshot);

        _ = services.AddOptions<ObservationOptions>()
            .Configure(options => CopyTo(snapshot, options))
            .ValidateOnStart();

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ObservationOptions>, ObservationOptionsValidator>());

        // The one identity. Every child below is configured from this instance and nothing resolves it again.
        services.TryAddSingleton(static serviceProvider =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<ObservationOptions>>().Value;
            return ObservationIdentityResolver.Resolve(options);
        });

        // A missing service name is reported by the options validation (ValidateOnStart, or the first access to the
        // options or the identity), never by a half-finished registration: the same services are always registered.
        if (snapshot.ConfigureLogging)
        {
            _ = services.AddAtyaLogging();
        }

        if (snapshot.ConfigureTracing)
        {
            _ = services.AddAtyaTracing();

            _ = services.AddOptions<TracingOptions>()
                .Configure<ObservationIdentity>((tracingOptions, identity) =>
                {
                    tracingOptions.ActivitySourceName = identity.ActivitySourceName;
                    tracingOptions.ActivitySourceVersion = identity.ServiceVersion;
                });
        }

        if (snapshot.ConfigureMetrics)
        {
            _ = services.AddAtyaMetrics();

            _ = services.AddOptions<MetricsOptions>()
                .Configure<ObservationIdentity>((metricsOptions, identity) =>
                {
                    metricsOptions.MeterName = identity.MeterName;
                    metricsOptions.MeterVersion = identity.ServiceVersion;
                });
        }

        return services;
    }

    private static void CopyTo(ObservationOptions source, ObservationOptions target)
    {
        target.ServiceName = source.ServiceName;
        target.ServiceVersion = source.ServiceVersion;
        target.ConfigureLogging = source.ConfigureLogging;
        target.ConfigureTracing = source.ConfigureTracing;
        target.ConfigureMetrics = source.ConfigureMetrics;
        target.ActivitySourceName = source.ActivitySourceName;
        target.MeterName = source.MeterName;
    }

    private sealed class ObservationOptionsValidator : IValidateOptions<ObservationOptions>
    {
        public ValidateOptionsResult Validate(string? name, ObservationOptions options)
        {
            _ = Guard.AgainstNull(options);

            return string.IsNullOrWhiteSpace(options.ServiceName)
                ? ValidateOptionsResult.Fail("ObservationOptions.ServiceName cannot be null or whitespace.")
                : ValidateOptionsResult.Success;
        }
    }
}
