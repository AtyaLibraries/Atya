// <copyright file="MeterProviderBuilderExtensions.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>
using Atya.Diagnostics.OpenTelemetry.Internal;
using Atya.Diagnostics.OpenTelemetry.Options;
using Atya.Foundation.Guards;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

namespace Atya.Diagnostics.OpenTelemetry.Metrics;

/// <summary>
/// Provides fluent extension methods for configuring the Atya
/// OpenTelemetry metrics pipeline on a <see cref="MeterProviderBuilder"/>.
/// </summary>
internal static class MeterProviderBuilderExtensions
{
    /// <summary>
    /// Configures the metrics pipeline with the Atya telemetry
    /// resource, meter, instrumentations, and exporters.
    /// </summary>
    /// <returns>The same <see cref="MeterProviderBuilder"/> instance.</returns>
    public static MeterProviderBuilder ConfigureAtyaMetrics(
        this MeterProviderBuilder builder,
        OpenTelemetryOptions options,
        ResourceBuilder resourceBuilder,
        string meterName)
    {
        _ = Guard.AgainstNull(builder);
        _ = Guard.AgainstNull(options);
        _ = Guard.AgainstNull(resourceBuilder);
        _ = Guard.AgainstNullOrWhiteSpace(meterName);

        _ = builder.ConfigureAtyaMetricsIdentity(options, resourceBuilder, meterName);
        _ = builder.ConfigureAtyaMetricsPipeline(options);

        return builder;
    }

    /// <summary>
    /// Projects the Observation identity: the resource and the Meter names. It registers no services, so it may run
    /// when the provider is built, after the identity has been resolved from the container.
    /// </summary>
    public static MeterProviderBuilder ConfigureAtyaMetricsIdentity(
        this MeterProviderBuilder builder,
        OpenTelemetryOptions options,
        ResourceBuilder resourceBuilder,
        string meterName)
    {
        _ = Guard.AgainstNull(builder);
        _ = Guard.AgainstNull(options);
        _ = Guard.AgainstNull(resourceBuilder);
        _ = Guard.AgainstNullOrWhiteSpace(meterName);

        _ = builder.SetResourceBuilder(resourceBuilder);
        foreach (var configuredMeterName in TelemetryNameNormalizer.Normalize(meterName, options.Meters))
        {
            _ = builder.AddMeter(configuredMeterName);
        }

        return builder;
    }

    /// <summary>
    /// Adds the configured instrumentations and exporters. These register services, so they run while the builder is
    /// still being configured.
    /// </summary>
    public static MeterProviderBuilder ConfigureAtyaMetricsPipeline(
        this MeterProviderBuilder builder,
        OpenTelemetryOptions options)
    {
        _ = Guard.AgainstNull(builder);
        _ = Guard.AgainstNull(options);

        _ = builder.AddConfiguredInstrumentations(options.Instrumentations);
        _ = builder.AddConfiguredExporters(options.Exporters);

        return builder;
    }

    private static MeterProviderBuilder AddConfiguredInstrumentations(
        this MeterProviderBuilder builder,
        OpenTelemetryInstrumentationOptions instrumentations)
    {
        if (instrumentations.AspNetCore.Enabled)
        {
            _ = builder.AddAspNetCoreInstrumentation();
        }

        if (instrumentations.HttpClient.Enabled)
        {
            _ = builder.AddHttpClientInstrumentation();
        }

        if (instrumentations.SqlClient.Enabled)
        {
            _ = builder.AddSqlClientInstrumentation();
        }

        if (instrumentations.Runtime.Enabled)
        {
            _ = builder.AddRuntimeInstrumentation();
        }

        return builder;
    }

    private static MeterProviderBuilder AddConfiguredExporters(
        this MeterProviderBuilder builder,
        OpenTelemetryExporterOptions exporters)
    {
        if (exporters.Console.Enabled)
        {
            _ = builder.AddConsoleExporter();
        }

        if (exporters.Otlp.Enabled)
        {
            _ = builder.AddOtlpExporter(otlp => OtlpExporterConfigurator.Apply(otlp, exporters.Otlp));
        }

        return builder;
    }
}
