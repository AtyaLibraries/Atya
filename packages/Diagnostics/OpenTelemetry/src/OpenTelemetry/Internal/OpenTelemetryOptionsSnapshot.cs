// <copyright file="OpenTelemetryOptionsSnapshot.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>
using Atya.Diagnostics.OpenTelemetry.Options;
using Atya.Foundation.Guards;

namespace Atya.Diagnostics.OpenTelemetry.Internal;

/// <summary>
/// Copies the single snapshot that the configure callback produced into the options pipeline, so the callback is
/// never invoked a second time.
/// </summary>
internal static class OpenTelemetryOptionsSnapshot
{
    public static void CopyTo(OpenTelemetryOptions source, OpenTelemetryOptions target)
    {
        _ = Guard.AgainstNull(source);
        _ = Guard.AgainstNull(target);

        CopyObservation(source, target);
        target.EnableTracing = source.EnableTracing;
        target.EnableMetrics = source.EnableMetrics;
        target.EnableLogging = source.EnableLogging;
        target.EnableObservationLogging = source.EnableObservationLogging;
        Replace(target.ActivitySources, source.ActivitySources);
        Replace(target.Meters, source.Meters);

        target.Resource.ServiceNamespace = source.Resource.ServiceNamespace;
        target.Resource.ServiceInstanceId = source.Resource.ServiceInstanceId;
        target.Resource.DeploymentEnvironment = source.Resource.DeploymentEnvironment;
        Replace(target.Resource.Attributes, source.Resource.Attributes);

        target.TraceSamplingRatio = source.TraceSamplingRatio;
        target.SqlTextRedactor = source.SqlTextRedactor;

        CopyToggle(source.Instrumentations.AspNetCore, target.Instrumentations.AspNetCore);
        CopyToggle(source.Instrumentations.HttpClient, target.Instrumentations.HttpClient);
        CopyDatabase(source.Instrumentations.SqlClient, target.Instrumentations.SqlClient);
#pragma warning disable CS0618 // The obsolete no-op options are still copied so the snapshot stays complete.
        CopyDatabase(source.Instrumentations.EntityFrameworkCore, target.Instrumentations.EntityFrameworkCore);
        CopyToggle(source.Instrumentations.GrpcClient, target.Instrumentations.GrpcClient);
#pragma warning restore CS0618
        CopyToggle(source.Instrumentations.Runtime, target.Instrumentations.Runtime);

        target.Logging.IncludeFormattedMessage = source.Logging.IncludeFormattedMessage;
        target.Logging.IncludeScopes = source.Logging.IncludeScopes;
        target.Logging.ParseStateValues = source.Logging.ParseStateValues;

        target.Exporters.Console.Enabled = source.Exporters.Console.Enabled;
        target.Exporters.Otlp.Enabled = source.Exporters.Otlp.Enabled;
        target.Exporters.Otlp.Endpoint = source.Exporters.Otlp.Endpoint;
        target.Exporters.Otlp.Protocol = source.Exporters.Otlp.Protocol;
        target.Exporters.Otlp.TimeoutMilliseconds = source.Exporters.Otlp.TimeoutMilliseconds;
        Replace(target.Exporters.Otlp.Headers, source.Exporters.Otlp.Headers);
    }

    private static void CopyObservation(OpenTelemetryOptions source, OpenTelemetryOptions target)
    {
        target.Observation.ServiceName = source.Observation.ServiceName;
        target.Observation.ServiceVersion = source.Observation.ServiceVersion;
        target.Observation.ConfigureLogging = source.Observation.ConfigureLogging;
        target.Observation.ConfigureTracing = source.Observation.ConfigureTracing;
        target.Observation.ConfigureMetrics = source.Observation.ConfigureMetrics;
        target.Observation.ActivitySourceName = source.Observation.ActivitySourceName;
        target.Observation.MeterName = source.Observation.MeterName;
    }

    private static void CopyToggle(InstrumentationToggle source, InstrumentationToggle target) =>
        target.Enabled = source.Enabled;

    private static void CopyDatabase(DatabaseInstrumentationOptions source, DatabaseInstrumentationOptions target)
    {
        target.Enabled = source.Enabled;
        target.CaptureSqlText = source.CaptureSqlText;
        target.EmitLegacyStatementAttribute = source.EmitLegacyStatementAttribute;
    }

    private static void Replace<TItem>(ICollection<TItem> target, IEnumerable<TItem> source)
    {
        target.Clear();
        foreach (var item in source)
        {
            target.Add(item);
        }
    }
}
