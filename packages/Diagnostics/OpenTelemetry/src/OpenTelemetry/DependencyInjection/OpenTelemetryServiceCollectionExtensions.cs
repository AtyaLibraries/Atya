// <copyright file="OpenTelemetryServiceCollectionExtensions.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>
using Atya.Diagnostics.OpenTelemetry.Internal;
using Atya.Diagnostics.OpenTelemetry.Logging;
using Atya.Diagnostics.OpenTelemetry.Metrics;
using Atya.Diagnostics.OpenTelemetry.Options;
using Atya.Diagnostics.OpenTelemetry.Tracing;
using Atya.Diagnostics.Observation.Models;
using Atya.Foundation.Guards;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Provides dependency injection extensions for registering the OpenTelemetry-based telemetry pipeline.
/// </summary>
public static class OpenTelemetryServiceCollectionExtensions
{
    private const string DefaultConfigurationSectionName = "OpenTelemetry";

    /// <summary>
    /// Registers the Atya telemetry pipeline including OpenTelemetry SDK,
    /// resource metadata, instrumentations, and exporters.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">A delegate used to configure <see cref="OpenTelemetryOptions"/>.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddAtyaOpenTelemetry(
        this IServiceCollection services,
        Action<OpenTelemetryOptions>? configure = null)
    {
        _ = Guard.AgainstNull(services);

        // The callback runs exactly once. Its result is the one snapshot that is validated, copied into the options
        // pipeline, and used for every provider registration below, so a callback that is not pure cannot make the
        // options, the Observation identity and the OpenTelemetry resource disagree.
        var snapshot = new OpenTelemetryOptions();
        configure?.Invoke(snapshot);
        ValidateBootstrapOptions(snapshot);

        // Register and validate options.
        _ = services.AddOptions<OpenTelemetryOptions>()
            .Configure(options => OpenTelemetryOptionsSnapshot.CopyTo(snapshot, options))
            .ValidateOnStart();

        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<OpenTelemetryOptions>, OpenTelemetryOptionsValidator>());

        // Diagnostics.Observation owns the identity: it normalizes and validates the service name and version and
        // the ActivitySource and Meter names, and registers Logging, Tracing and Metrics from them.
        _ = services.AddAtyaObservation(observationOptions =>
        {
            observationOptions.ServiceName = snapshot.Observation.ServiceName;
            observationOptions.ServiceVersion = snapshot.Observation.ServiceVersion;
            observationOptions.ActivitySourceName = snapshot.Observation.ActivitySourceName;
            observationOptions.MeterName = snapshot.Observation.MeterName;
            observationOptions.ConfigureLogging = snapshot.EnableObservationLogging;
            observationOptions.ConfigureTracing = snapshot.EnableTracing;
            observationOptions.ConfigureMetrics = snapshot.EnableMetrics;
        });

        // OpenTelemetry only projects that identity into the resource and adds its own enrichment. The providers are
        // configured when they are built, from the one ObservationIdentity in the container, never from a copy made
        // at registration time.
        var otelBuilder = services.AddOpenTelemetry();

        // Instrumentations and exporters register services, so they are added while the builders are configured. The
        // resource and the source and meter names come from the identity, so they are added when the providers are
        // built (that step registers no services).
        if (snapshot.EnableLogging)
        {
            _ = otelBuilder.WithLogging(
                logging => logging.ConfigureAtyaLoggingPipeline(snapshot),
                loggingOptions => loggingOptions.ConfigureAtyaLogging(snapshot.Logging));
            _ = services.ConfigureOpenTelemetryLoggerProvider((serviceProvider, builder) =>
                builder.ConfigureAtyaLoggingIdentity(CreateResource(serviceProvider, snapshot)));
        }

        if (snapshot.EnableTracing)
        {
            _ = otelBuilder.WithTracing(tracing => tracing.ConfigureAtyaTracingPipeline(snapshot));
            _ = services.ConfigureOpenTelemetryTracerProvider((serviceProvider, builder) =>
                builder.ConfigureAtyaTracingIdentity(
                    snapshot,
                    CreateResource(serviceProvider, snapshot),
                    serviceProvider.GetRequiredService<ObservationIdentity>().ActivitySourceName));
        }

        if (snapshot.EnableMetrics)
        {
            _ = otelBuilder.WithMetrics(metrics => metrics.ConfigureAtyaMetricsPipeline(snapshot));
            _ = services.ConfigureOpenTelemetryMeterProvider((serviceProvider, builder) =>
                builder.ConfigureAtyaMetricsIdentity(
                    snapshot,
                    CreateResource(serviceProvider, snapshot),
                    serviceProvider.GetRequiredService<ObservationIdentity>().MeterName));
        }

        return services;
    }

    /// <summary>
    /// Registers the Atya telemetry pipeline using an application configuration section.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration root.</param>
    /// <param name="sectionName">The configuration section name. Defaults to <c>OpenTelemetry</c>.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddAtyaOpenTelemetry(
        this IServiceCollection services,
        IConfiguration configuration,
        string sectionName = DefaultConfigurationSectionName)
    {
        _ = Guard.AgainstNull(services);
        _ = Guard.AgainstNull(configuration);

        var normalizedSectionName = Guard.AgainstNullOrWhiteSpace(sectionName).Trim();
        var section = configuration.GetSection(normalizedSectionName);

        return services.AddAtyaOpenTelemetry(options => section.Bind(options));
    }

    private static ResourceBuilder CreateResource(IServiceProvider serviceProvider, OpenTelemetryOptions snapshot) =>
        ResourceBuilderFactory.Create(serviceProvider.GetRequiredService<ObservationIdentity>(), snapshot.Resource);

    private static void ValidateBootstrapOptions(OpenTelemetryOptions options)
    {
        var validationResult = new OpenTelemetryOptionsValidator().Validate(string.Empty, options);
        if (validationResult.Succeeded)
        {
            return;
        }

        throw new OptionsValidationException(
            string.Empty,
            typeof(OpenTelemetryOptions),
            validationResult.Failures);
    }
}
