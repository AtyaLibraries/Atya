using System.Diagnostics;
using Atya.Diagnostics.OpenTelemetry.Internal;
using Atya.Diagnostics.OpenTelemetry.Options;
using Atya.Diagnostics.OpenTelemetry.Tracing;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace OpenTelemetry.UnitTests.Internal;

/// <summary>
/// ATYA-067: the production controls have observable effects, and the options that do nothing say so.
/// </summary>
public sealed class ProductionControlsTests
{
    private const string SourceName = "Orders.ProductionControls";

    [Fact]
    public void The_Legacy_Statement_Attribute_Is_Only_Emitted_When_Asked_For()
    {
        using var current = new Activity("current").Start();
        using var legacy = new Activity("legacy").Start();

        DatabaseInstrumentationEnricher.EnrichWithSqlText(current, "SELECT 1", new DatabaseInstrumentationOptions());
        DatabaseInstrumentationEnricher.EnrichWithSqlText(
            legacy,
            "SELECT 1",
            new DatabaseInstrumentationOptions { EmitLegacyStatementAttribute = true });

        _ = current.Tags.Select(t => t.Key).Should().BeEquivalentTo("db.query.text");
        _ = legacy.Tags.Select(t => t.Key).Should().BeEquivalentTo("db.query.text", "db.statement");
    }

    [Fact]
    public void The_Redaction_Hook_Controls_What_Reaches_The_Span()
    {
        using var redacted = new Activity("redacted").Start();
        using var legacy = new Activity("legacy").Start();
        using var dropped = new Activity("dropped").Start();
        static string? Mask(string sql) => sql.Replace("secret", "***", StringComparison.Ordinal);

        DatabaseInstrumentationEnricher.EnrichWithSqlText(redacted, "SELECT 'secret'", null, Mask);
        DatabaseInstrumentationEnricher.EnrichWithSqlText(
            legacy,
            "SELECT 'secret'",
            new DatabaseInstrumentationOptions { EmitLegacyStatementAttribute = true },
            Mask);
        DatabaseInstrumentationEnricher.EnrichWithSqlText(dropped, "SELECT 'secret'", null, static _ => null);

        _ = redacted.Tags.Should().ContainSingle(t => t.Key == "db.query.text" && t.Value == "SELECT '***'");
        _ = legacy.Tags.Should().OnlyContain(t => t.Value == "SELECT '***'", "both attributes carry the redacted text");
        _ = dropped.Tags.Should().BeEmpty();
    }

    [Fact]
    public void A_Throwing_Redaction_Hook_Never_Leaks_The_Statement_Or_Breaks_The_Caller()
    {
        using var activity = new Activity("database").Start();

        var act = () => DatabaseInstrumentationEnricher.EnrichWithSqlText(
            activity,
            "SELECT 'secret'",
            null,
            static _ => throw new InvalidOperationException("boom"));

        _ = act.Should().NotThrow();
        _ = activity.Tags.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0d, 0)]
    [InlineData(1d, 1)]
    public void The_Sampling_Ratio_Decides_Whether_Root_Spans_Are_Recorded(double ratio, int expectedSpans)
    {
        var options = Options();
        options.TraceSamplingRatio = ratio;
        var exported = new List<Activity>();
        using var source = new ActivitySource(SourceName);
        var builder = Sdk.CreateTracerProviderBuilder()
            .AddProcessor(new CollectingProcessor(exported))
            .ConfigureAtyaTracing(options, ResourceBuilder.CreateDefault(), SourceName);
        using var provider = builder.Build();

        for (var i = 0; i < 20; i++)
        {
            using var activity = source.StartActivity("work");
        }

        _ = exported.Count.Should().Be(expectedSpans * 20);
    }

    [Fact]
    public void A_Child_Span_Follows_Its_Sampled_Parent_Even_At_Ratio_Zero()
    {
        var options = Options();
        options.TraceSamplingRatio = 0d;
        var exported = new List<Activity>();
        using var source = new ActivitySource(SourceName);
        using var provider = Sdk.CreateTracerProviderBuilder()
            .AddProcessor(new CollectingProcessor(exported))
            .ConfigureAtyaTracing(options, ResourceBuilder.CreateDefault(), SourceName)
            .Build();
        var sampledParent = new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded, isRemote: true);

        using (var child = source.StartActivity("child", ActivityKind.Server, sampledParent))
        {
            _ = child.Should().NotBeNull("a sampled parent decides, so one trace is never partially recorded");
        }

        _ = exported.Should().ContainSingle();
    }

    [Fact]
    public void Without_A_Ratio_The_Sdk_Default_Sampler_Stays_In_Place()
    {
        var exported = new List<Activity>();
        using var source = new ActivitySource(SourceName);
        using var provider = Sdk.CreateTracerProviderBuilder()
            .AddProcessor(new CollectingProcessor(exported))
            .ConfigureAtyaTracing(Options(), ResourceBuilder.CreateDefault(), SourceName)
            .Build();

        using (source.StartActivity("work"))
        {
        }

        _ = exported.Should().ContainSingle();
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void A_Sampling_Ratio_Outside_Zero_And_One_Is_Rejected(double ratio)
    {
        var options = Options();
        options.TraceSamplingRatio = ratio;

        var result = new OpenTelemetryOptionsValidator().Validate(null, options);

        _ = result.Failed.Should().BeTrue();
        _ = result.Failures.Should().Contain(f => f.Contains("TraceSamplingRatio", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(0.25)]
    [InlineData(1d)]
    public void A_Sampling_Ratio_Between_Zero_And_One_Is_Accepted(double ratio)
    {
        var options = Options();
        options.TraceSamplingRatio = ratio;

        _ = new OpenTelemetryOptionsValidator().Validate(null, options).Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("ftp://collector.example.com:4317")]
    [InlineData("file:///etc/passwd")]
    public void An_Endpoint_That_Is_Not_Http_Or_Https_Is_Rejected(string endpoint)
    {
        var options = Options();
        options.Exporters.Otlp.Enabled = true;
        options.Exporters.Otlp.Endpoint = endpoint;

        var result = new OpenTelemetryOptionsValidator().Validate(null, options);

        _ = result.Failures.Should().Contain(f => f.Contains("http or https", StringComparison.Ordinal));
    }

    [Fact]
    public void An_Endpoint_With_Embedded_Credentials_Is_Rejected_Without_Echoing_Them()
    {
        var options = Options();
        options.Exporters.Otlp.Enabled = true;
        options.Exporters.Otlp.Endpoint = "https://user:hunter2@collector.example.com";

        var result = new OpenTelemetryOptionsValidator().Validate(null, options);

        _ = result.Failures.Should().Contain(f => f.Contains("credentials", StringComparison.Ordinal));
        _ = result.Failures.Should().NotContain(f => f.Contains("hunter2", StringComparison.Ordinal));
    }

    [Fact]
    public void An_Invalid_Endpoint_Failure_Does_Not_Echo_The_Value()
    {
        var options = Options();
        options.Exporters.Otlp.Enabled = true;
        options.Exporters.Otlp.Endpoint = "token=abc123";

        var result = new OpenTelemetryOptionsValidator().Validate(null, options);

        _ = result.Failures.Should().NotContain(f => f.Contains("abc123", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void A_Non_Positive_Export_Timeout_Is_Rejected(int timeout)
    {
        var options = Options();
        options.Exporters.Otlp.Enabled = true;
        options.Exporters.Otlp.TimeoutMilliseconds = timeout;

        var result = new OpenTelemetryOptionsValidator().Validate(null, options);

        _ = result.Failures.Should().Contain(f => f.Contains("TimeoutMilliseconds", StringComparison.Ordinal));
    }

    [Fact]
    public void The_Export_Timeout_Reaches_The_Exporter()
    {
        var exporter = new OtlpExporterOptions();

        OtlpExporterConfigurator.Apply(exporter, new OtlpOptions { TimeoutMilliseconds = 1234 });

        _ = exporter.TimeoutMilliseconds.Should().Be(1234);
    }

    [Fact]
    public void The_New_Options_Survive_The_Snapshot_Copy()
    {
        var source = Options();
        static string? Redact(string sql) => sql;
        source.TraceSamplingRatio = 0.5;
        source.SqlTextRedactor = Redact;
        source.Instrumentations.SqlClient.EmitLegacyStatementAttribute = true;
        source.Exporters.Otlp.TimeoutMilliseconds = 777;
        var target = Options();

        OpenTelemetryOptionsSnapshot.CopyTo(source, target);

        _ = target.TraceSamplingRatio.Should().Be(0.5);
        _ = target.SqlTextRedactor.Should().BeSameAs(source.SqlTextRedactor);
        _ = target.Instrumentations.SqlClient.EmitLegacyStatementAttribute.Should().BeTrue();
        _ = target.Exporters.Otlp.TimeoutMilliseconds.Should().Be(777);
    }

    [Theory]
    [InlineData("EntityFrameworkCore")]
    [InlineData("GrpcClient")]
    public void Options_That_Do_Nothing_Are_Marked_Obsolete(string property)
    {
        var info = typeof(OpenTelemetryInstrumentationOptions).GetProperty(property);

        _ = info.Should().NotBeNull();
        var obsolete = info!.GetCustomAttributes(typeof(ObsoleteAttribute), inherit: false).Cast<ObsoleteAttribute>().Single();
        _ = obsolete.IsError.Should().BeFalse("marking is additive; removal waits for the next major");
        _ = obsolete.Message.Should().Contain("no effect", Exactly.Once());
    }

    private static OpenTelemetryOptions Options()
    {
        var options = new OpenTelemetryOptions();
        options.Observation.ServiceName = "Orders";
        return options;
    }

    private sealed class CollectingProcessor(List<Activity> exported) : BaseProcessor<Activity>
    {
        public override void OnEnd(Activity data) => exported.Add(data);
    }
}
