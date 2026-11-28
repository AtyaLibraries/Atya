namespace Atya.Http.Client.UnitTests;

public sealed class AtyaHttpClientOptionsTests
{
    [Fact]
    public void CorrelationIdHeaderName_Should_Default_To_Atya_Web_Header()
    {
        var options = new AtyaHttpClientOptions();

        options.CorrelationIdHeaderName.Should().Be("X-Correlation-ID");
    }

    [Fact]
    public void CorrelationIdHeaderName_Should_Trim_Value()
    {
        var options = new AtyaHttpClientOptions
        {
            CorrelationIdHeaderName = " X-Request-ID ",
        };

        options.CorrelationIdHeaderName.Should().Be("X-Request-ID");
    }

    [Fact]
    public void CorrelationIdHeaderName_Should_Reject_Blank_Value()
    {
        var options = new AtyaHttpClientOptions();

        var act = () => options.CorrelationIdHeaderName = " ";

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void CorrelationIdAccessor_Should_Reject_Null_Value()
    {
        var options = new AtyaHttpClientOptions();

        var act = () => options.CorrelationIdAccessor = null!;

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Defaults_Should_Match_The_Documented_Bounds()
    {
        var options = new AtyaHttpClientOptions();

        options.MaxResponseBodyBytes.Should().Be(1_048_576);
        options.MaxProblemBodyBytes.Should().Be(65_536);
        options.MaxJsonDepth.Should().Be(32);
        options.ErrorTarget.Should().Be(AtyaHttpErrorTarget.OriginAndPath);
        options.StatusKindOverrides.Should().BeEmpty();
    }

    [Fact]
    public void Bounds_Should_Reject_Non_Positive_Values()
    {
        var options = new AtyaHttpClientOptions();

        options.Invoking(o => o.MaxResponseBodyBytes = 0).Should().Throw<ArgumentOutOfRangeException>();
        options.Invoking(o => o.MaxProblemBodyBytes = 0).Should().Throw<ArgumentOutOfRangeException>();
        options.Invoking(o => o.MaxJsonDepth = 0).Should().Throw<ArgumentOutOfRangeException>();
        options.Invoking(o => o.CorrelationPolicy = null!).Should().Throw<ArgumentNullException>();
    }
}
