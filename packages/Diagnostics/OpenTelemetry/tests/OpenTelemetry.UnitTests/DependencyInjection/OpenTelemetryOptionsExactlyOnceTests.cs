#pragma warning disable CS0618 // These tests keep covering the obsolete no-op options until they are removed in 3.0.
using Atya.Diagnostics.Observation.Models;
using Atya.Diagnostics.Observation.Options;
using Atya.Diagnostics.OpenTelemetry.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace OpenTelemetry.UnitTests.DependencyInjection;

/// <summary>
/// ATYA-066: the configure callback runs exactly once per registration, and Diagnostics.Observation owns the identity
/// that the OpenTelemetry resource projects.
/// </summary>
public sealed class OpenTelemetryOptionsExactlyOnceTests
{
    [Fact]
    public void Configure_Callback_Runs_Exactly_Once_Per_Registration()
    {
        var calls = 0;
        var services = NewServices();
        _ = services.AddAtyaOpenTelemetry(options =>
        {
            calls++;
            options.Observation.ServiceName = "Samples.Once";
        });

        using var provider = services.BuildServiceProvider();
        _ = provider.GetRequiredService<IOptions<OpenTelemetryOptions>>().Value;
        _ = provider.GetRequiredService<IOptions<ObservationOptions>>().Value;
        _ = provider.GetRequiredService<ObservationIdentity>();
        _ = provider.GetRequiredService<TracerProvider>();
        _ = provider.GetRequiredService<MeterProvider>();

        _ = calls.Should().Be(1);
    }

    [Fact]
    public void A_Non_Pure_Callback_Gives_The_Options_And_The_Resource_The_Same_Values()
    {
        var calls = 0;
        var services = NewServices();
        _ = services.AddAtyaOpenTelemetry(options =>
        {
            options.Observation.ServiceName = "Samples.NonPure";
            options.Observation.ServiceVersion = "1.0." + (++calls);
            options.Resource.ServiceInstanceId = "instance-" + calls;
        });

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<OpenTelemetryOptions>>().Value;
        var identity = provider.GetRequiredService<ObservationIdentity>();
        var attributes = Attributes(provider.GetRequiredService<TracerProvider>().GetResource());

        _ = options.Resource.ServiceInstanceId.Should().Be("instance-1");
        _ = options.Observation.ServiceVersion.Should().Be("1.0.1");
        _ = identity.ServiceVersion.Should().Be("1.0.1");
        _ = attributes["service.instance.id"].Should().Be("instance-1");
        _ = attributes["service.version"].Should().Be("1.0.1");
    }

    [Fact]
    public void The_Resource_Projects_The_Identity_That_Observation_Owns_Even_After_A_Late_Configure()
    {
        var services = NewServices();
        _ = services.AddAtyaOpenTelemetry(options => options.Observation.ServiceName = "Samples.Early");
        _ = services.Configure<ObservationOptions>(options =>
        {
            options.ServiceName = "Samples.Late";
            options.ServiceVersion = "2.0.0";
        });

        using var provider = services.BuildServiceProvider();
        var identity = provider.GetRequiredService<ObservationIdentity>();
        var tracing = Attributes(provider.GetRequiredService<TracerProvider>().GetResource());
        var metrics = Attributes(provider.GetRequiredService<MeterProvider>().GetResource());

        _ = identity.ServiceName.Should().Be("Samples.Late");
        _ = tracing["service.name"].Should().Be("Samples.Late");
        _ = tracing["service.version"].Should().Be("2.0.0");
        _ = metrics["service.name"].Should().Be("Samples.Late");
        _ = metrics["service.version"].Should().Be("2.0.0");
    }

    [Fact]
    public void Resource_Enrichment_Cannot_Override_The_Service_Identity()
    {
        var services = NewServices();
        _ = services.AddAtyaOpenTelemetry(options =>
        {
            options.Observation.ServiceName = "Samples.Identity";
            options.Observation.ServiceVersion = "4.5.6";
            options.Resource.ServiceNamespace = "samples";
            options.Resource.ServiceInstanceId = "instance-7";
            options.Resource.DeploymentEnvironment = "test";
            options.Resource.Attributes["service.name"] = "hijacked";
            options.Resource.Attributes["service.version"] = "0.0.0";
            options.Resource.Attributes["team"] = "platform";
        });

        using var provider = services.BuildServiceProvider();
        var attributes = Attributes(provider.GetRequiredService<TracerProvider>().GetResource());

        _ = attributes["service.name"].Should().Be("Samples.Identity");
        _ = attributes["service.version"].Should().Be("4.5.6");
        _ = attributes["service.namespace"].Should().Be("samples");
        _ = attributes["service.instance.id"].Should().Be("instance-7");
        _ = attributes["deployment.environment.name"].Should().Be("test");
        _ = attributes["team"].Should().Be("platform");
    }

    [Fact]
    public void Every_Option_Survives_The_Copy_Into_The_Options_Pipeline()
    {
        var services = NewServices();
        _ = services.AddAtyaOpenTelemetry(options =>
        {
            options.Observation.ServiceName = "Samples.All";
            options.Observation.ServiceVersion = "3.2.1";
            options.Observation.ActivitySourceName = "Samples.All.Traces";
            options.Observation.MeterName = "Samples.All.Meters";
            options.EnableTracing = false;
            options.EnableMetrics = false;
            options.EnableLogging = true;
            options.EnableObservationLogging = true;
            options.ActivitySources.Add("Extra.Source");
            options.Meters.Add("Extra.Meter");
            options.Resource.ServiceNamespace = "ns";
            options.Resource.ServiceInstanceId = "inst";
            options.Resource.DeploymentEnvironment = "prod";
            options.Resource.Attributes["a"] = "b";
            options.Instrumentations.AspNetCore.Enabled = true;
            options.Instrumentations.HttpClient.Enabled = true;
            options.Instrumentations.SqlClient.Enabled = true;
            options.Instrumentations.SqlClient.CaptureSqlText = true;
            options.Instrumentations.EntityFrameworkCore.Enabled = true;
            options.Instrumentations.EntityFrameworkCore.CaptureSqlText = true;
            options.Instrumentations.GrpcClient.Enabled = true;
            options.Instrumentations.Runtime.Enabled = true;
            options.Logging.IncludeFormattedMessage = false;
            options.Logging.IncludeScopes = false;
            options.Logging.ParseStateValues = false;
            options.Exporters.Console.Enabled = true;
            options.Exporters.Otlp.Enabled = true;
            options.Exporters.Otlp.Endpoint = "http://collector:4317";
            options.Exporters.Otlp.Protocol = OtlpExportProtocol.HttpProtobuf;
            options.Exporters.Otlp.Headers["x-key"] = "v";
        });

        using var provider = services.BuildServiceProvider();
        var actual = provider.GetRequiredService<IOptions<OpenTelemetryOptions>>().Value;

        _ = actual.Observation.ServiceName.Should().Be("Samples.All");
        _ = actual.Observation.MeterName.Should().Be("Samples.All.Meters");
        _ = actual.EnableTracing.Should().BeFalse();
        _ = actual.EnableLogging.Should().BeTrue();
        _ = actual.ActivitySources.Should().Equal("Extra.Source");
        _ = actual.Meters.Should().Equal("Extra.Meter");
        _ = actual.Resource.Attributes.Should().Contain("a", "b");
        _ = actual.Instrumentations.EntityFrameworkCore.CaptureSqlText.Should().BeTrue();
        _ = actual.Instrumentations.GrpcClient.Enabled.Should().BeTrue();
        _ = actual.Logging.ParseStateValues.Should().BeFalse();
        _ = actual.Exporters.Otlp.Protocol.Should().Be(OtlpExportProtocol.HttpProtobuf);
        _ = actual.Exporters.Otlp.Headers.Should().Contain("x-key", "v");
    }

    private static ServiceCollection NewServices()
    {
        var services = new ServiceCollection();
        _ = services.AddLogging();
        return services;
    }

    private static Dictionary<string, object?> Attributes(Resource resource) =>
        resource.Attributes.ToDictionary(attribute => attribute.Key, attribute => (object?)attribute.Value, StringComparer.Ordinal);
}
