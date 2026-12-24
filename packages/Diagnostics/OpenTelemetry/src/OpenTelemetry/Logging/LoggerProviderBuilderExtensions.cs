// <copyright file="LoggerProviderBuilderExtensions.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>
using Atya.Diagnostics.OpenTelemetry.Internal;
using Atya.Diagnostics.OpenTelemetry.Options;
using Atya.Foundation.Guards;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;

namespace Atya.Diagnostics.OpenTelemetry.Logging;

/// <summary>
/// Provides fluent extension methods for configuring the Atya
/// OpenTelemetry logging pipeline on a <see cref="LoggerProviderBuilder"/>.
/// </summary>
internal static class LoggerProviderBuilderExtensions
{
    /// <summary>
    /// Configures the logging pipeline with the Atya telemetry
    /// resource and exporters.
    /// </summary>
    /// <returns>The same <see cref="LoggerProviderBuilder"/> instance.</returns>
    public static LoggerProviderBuilder ConfigureAtyaLogging(
        this LoggerProviderBuilder builder,
        OpenTelemetryOptions options,
        ResourceBuilder resourceBuilder)
    {
        _ = Guard.AgainstNull(builder);
        _ = Guard.AgainstNull(options);
        _ = Guard.AgainstNull(resourceBuilder);

        _ = builder.ConfigureAtyaLoggingIdentity(resourceBuilder);
        _ = builder.ConfigureAtyaLoggingPipeline(options);

        return builder;
    }

    /// <summary>
    /// Projects the Observation identity into the logging resource. It registers no services, so it may run when the
    /// provider is built.
    /// </summary>
    public static LoggerProviderBuilder ConfigureAtyaLoggingIdentity(
        this LoggerProviderBuilder builder,
        ResourceBuilder resourceBuilder)
    {
        _ = Guard.AgainstNull(builder);
        _ = Guard.AgainstNull(resourceBuilder);

        return builder.SetResourceBuilder(resourceBuilder);
    }

    /// <summary>
    /// Adds the configured exporters. These register services, so they run while the builder is still being configured.
    /// </summary>
    public static LoggerProviderBuilder ConfigureAtyaLoggingPipeline(
        this LoggerProviderBuilder builder,
        OpenTelemetryOptions options)
    {
        _ = Guard.AgainstNull(builder);
        _ = Guard.AgainstNull(options);

        return builder.AddConfiguredExporters(options.Exporters);
    }

    private static LoggerProviderBuilder AddConfiguredExporters(
        this LoggerProviderBuilder builder,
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
