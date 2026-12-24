// <copyright file="TracerProviderBuilderExtensions.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>
using Atya.Diagnostics.OpenTelemetry.Internal;
using Atya.Diagnostics.OpenTelemetry.Options;
using Atya.Foundation.Guards;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Atya.Diagnostics.OpenTelemetry.Tracing;

/// <summary>
/// Provides fluent extension methods for configuring the Atya
/// OpenTelemetry tracing pipeline on a <see cref="TracerProviderBuilder"/>.
/// </summary>
internal static class TracerProviderBuilderExtensions
{
    /// <summary>
    /// Configures the tracing pipeline with the Atya telemetry
    /// resource, activity source, instrumentations, and exporters.
    /// </summary>
    /// <returns>The same <see cref="TracerProviderBuilder"/> instance.</returns>
    public static TracerProviderBuilder ConfigureAtyaTracing(
        this TracerProviderBuilder builder,
        OpenTelemetryOptions options,
        ResourceBuilder resourceBuilder,
        string activitySourceName)
    {
        _ = Guard.AgainstNull(builder);
        _ = Guard.AgainstNull(options);
        _ = Guard.AgainstNull(resourceBuilder);
        _ = Guard.AgainstNullOrWhiteSpace(activitySourceName);

        _ = builder.ConfigureAtyaTracingIdentity(options, resourceBuilder, activitySourceName);
        _ = builder.ConfigureAtyaTracingPipeline(options);

        return builder;
    }

    /// <summary>
    /// Projects the Observation identity: the resource and the ActivitySource names. It registers no services, so it
    /// may run when the provider is built, after the identity has been resolved from the container.
    /// </summary>
    public static TracerProviderBuilder ConfigureAtyaTracingIdentity(
        this TracerProviderBuilder builder,
        OpenTelemetryOptions options,
        ResourceBuilder resourceBuilder,
        string activitySourceName)
    {
        _ = Guard.AgainstNull(builder);
        _ = Guard.AgainstNull(options);
        _ = Guard.AgainstNull(resourceBuilder);
        _ = Guard.AgainstNullOrWhiteSpace(activitySourceName);

        _ = builder.SetResourceBuilder(resourceBuilder);
        foreach (var sourceName in TelemetryNameNormalizer.Normalize(activitySourceName, options.ActivitySources))
        {
            _ = builder.AddSource(sourceName);
        }

        return builder;
    }

    /// <summary>
    /// Adds the configured instrumentations and exporters. These register services, so they run while the builder is
    /// still being configured.
    /// </summary>
    public static TracerProviderBuilder ConfigureAtyaTracingPipeline(
        this TracerProviderBuilder builder,
        OpenTelemetryOptions options)
    {
        _ = Guard.AgainstNull(builder);
        _ = Guard.AgainstNull(options);

        if (options.TraceSamplingRatio is { } ratio)
        {
            _ = builder.SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(ratio)));
        }

        _ = builder.AddConfiguredInstrumentations(options);
        _ = builder.AddConfiguredExporters(options.Exporters);

        return builder;
    }

    private static TracerProviderBuilder AddConfiguredInstrumentations(
        this TracerProviderBuilder builder,
        OpenTelemetryOptions options)
    {
        var instrumentations = options.Instrumentations;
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
            _ = builder.AddSqlClientInstrumentation(sqlClient =>
            {
                if (instrumentations.SqlClient.CaptureSqlText)
                {
                    var sql = instrumentations.SqlClient;
                    var redactor = options.SqlTextRedactor;
                    sqlClient.EnrichWithSqlCommand = (activity, command) =>
                        DatabaseInstrumentationEnricher.EnrichWithSqlCommandText(activity, command, sql, redactor);
                }
            });
        }

        return builder;
    }

    private static TracerProviderBuilder AddConfiguredExporters(
        this TracerProviderBuilder builder,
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
