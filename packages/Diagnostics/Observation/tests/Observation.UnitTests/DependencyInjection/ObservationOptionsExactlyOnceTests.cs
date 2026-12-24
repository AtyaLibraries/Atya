using Atya.Diagnostics.Metrics.Options;
using Atya.Diagnostics.Observation.Models;
using Atya.Diagnostics.Observation.Options;
using Atya.Diagnostics.Tracing.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Observation.UnitTests.DependencyInjection;

/// <summary>
/// ATYA-066: the configure callback runs exactly once per registration, and every consumer sees one identity.
/// </summary>
public sealed class ObservationOptionsExactlyOnceTests
{
    [Fact]
    public void Configure_Callback_Runs_Exactly_Once_Per_Registration()
    {
        var calls = 0;
        var services = new ServiceCollection();
        _ = services.AddAtyaObservation(options =>
        {
            calls++;
            options.ServiceName = "Samples.Once";
        });

        using var provider = services.BuildServiceProvider();
        _ = provider.GetRequiredService<ObservationIdentity>();
        _ = provider.GetRequiredService<IOptions<ObservationOptions>>().Value;
        _ = provider.GetRequiredService<IOptions<TracingOptions>>().Value;
        _ = provider.GetRequiredService<IOptions<MetricsOptions>>().Value;
        using var scope = provider.CreateScope();
        _ = scope.ServiceProvider.GetRequiredService<IOptionsSnapshot<ObservationOptions>>().Value;

        _ = calls.Should().Be(1);
    }

    [Fact]
    public void A_Non_Pure_Callback_Gives_Every_Consumer_The_Same_Identity()
    {
        var calls = 0;
        var services = new ServiceCollection();
        _ = services.AddAtyaObservation(options =>
        {
            options.ServiceName = "Samples.NonPure";
            options.ServiceVersion = "1.0." + (++calls);
        });

        using var provider = services.BuildServiceProvider();
        var identity = provider.GetRequiredService<ObservationIdentity>();
        var options = provider.GetRequiredService<IOptions<ObservationOptions>>().Value;
        var tracing = provider.GetRequiredService<IOptions<TracingOptions>>().Value;
        var metrics = provider.GetRequiredService<IOptions<MetricsOptions>>().Value;

        _ = identity.ServiceVersion.Should().Be("1.0.1");
        _ = options.ServiceVersion.Should().Be(identity.ServiceVersion);
        _ = tracing.ActivitySourceVersion.Should().Be(identity.ServiceVersion);
        _ = metrics.MeterVersion.Should().Be(identity.ServiceVersion);
        _ = provider.GetRequiredService<ObservationIdentity>().Should().BeSameAs(identity);
    }

    [Fact]
    public void A_Late_Configure_Reaches_The_Identity_And_Every_Child()
    {
        var services = new ServiceCollection();
        _ = services.AddAtyaObservation(options => options.ServiceName = "Samples.Early");
        _ = services.Configure<ObservationOptions>(options =>
        {
            options.ServiceName = "Samples.Late";
            options.ServiceVersion = "9.9.9";
        });

        using var provider = services.BuildServiceProvider();
        var identity = provider.GetRequiredService<ObservationIdentity>();
        var tracing = provider.GetRequiredService<IOptions<TracingOptions>>().Value;
        var metrics = provider.GetRequiredService<IOptions<MetricsOptions>>().Value;

        _ = identity.ServiceName.Should().Be("Samples.Late");
        _ = tracing.ActivitySourceName.Should().Be("Samples.Late");
        _ = tracing.ActivitySourceVersion.Should().Be("9.9.9");
        _ = metrics.MeterName.Should().Be("Samples.Late");
        _ = metrics.MeterVersion.Should().Be("9.9.9");
    }

    [Fact]
    public void A_Service_Name_Supplied_Only_By_A_Late_Configure_Still_Registers_Every_Child()
    {
        var services = new ServiceCollection();
        _ = services.AddAtyaObservation();
        _ = services.Configure<ObservationOptions>(options => options.ServiceName = "Samples.OnlyLate");

        using var provider = services.BuildServiceProvider();
        var identity = provider.GetRequiredService<ObservationIdentity>();
        var tracing = provider.GetRequiredService<IOptions<TracingOptions>>().Value;
        var metrics = provider.GetRequiredService<IOptions<MetricsOptions>>().Value;

        _ = identity.ServiceName.Should().Be("Samples.OnlyLate");
        _ = tracing.ActivitySourceName.Should().Be("Samples.OnlyLate");
        _ = metrics.MeterName.Should().Be("Samples.OnlyLate");
    }

    [Fact]
    public void Every_Option_Survives_The_Copy_Into_The_Options_Pipeline()
    {
        var expected = new ObservationOptions
        {
            ServiceName = "Samples.All",
            ServiceVersion = "3.2.1",
            ConfigureLogging = false,
            ConfigureTracing = false,
            ConfigureMetrics = false,
            ActivitySourceName = "Samples.All.Traces",
            MeterName = "Samples.All.Meters",
        };
        var services = new ServiceCollection();
        _ = services.AddAtyaObservation(options =>
        {
            options.ServiceName = expected.ServiceName;
            options.ServiceVersion = expected.ServiceVersion;
            options.ConfigureLogging = expected.ConfigureLogging;
            options.ConfigureTracing = expected.ConfigureTracing;
            options.ConfigureMetrics = expected.ConfigureMetrics;
            options.ActivitySourceName = expected.ActivitySourceName;
            options.MeterName = expected.MeterName;
        });

        using var provider = services.BuildServiceProvider();

        _ = provider.GetRequiredService<IOptions<ObservationOptions>>().Value.Should().BeEquivalentTo(expected);
        _ = typeof(ObservationOptions).GetProperties().Should().HaveCount(7, "a new option must also be copied into the pipeline and added to this test");
    }

    [Fact]
    public void A_Missing_Service_Name_Registers_The_Same_Services_And_Fails_Validation_Instead()
    {
        var withName = new ServiceCollection();
        _ = withName.AddAtyaObservation(options => options.ServiceName = "Samples.Named");
        var withoutName = new ServiceCollection();
        _ = withoutName.AddAtyaObservation();

        _ = withoutName.Select(descriptor => descriptor.ServiceType).Should().BeEquivalentTo(withName.Select(descriptor => descriptor.ServiceType));
        using var provider = withoutName.BuildServiceProvider();
        var act = () => provider.GetRequiredService<ObservationIdentity>();
        _ = act.Should().Throw<OptionsValidationException>();
    }
}
