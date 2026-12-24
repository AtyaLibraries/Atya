using System.Text.Json;
using Atya.Foundation.Results.Serialization;

namespace Atya.Foundation.Results.UnitTests.Serialization;

public sealed class NonWireResultTests
{
    private static readonly JsonSerializerOptions s_customOptions = new() { Converters = { new ErrorOnlyResultConverter() } };

    private static readonly Error Failed = new("atya.test.failed", "The operation failed.");

    [Fact]
    public void Serialize_Result_FailsWithAClearNotSupportedMessage_NotAThrowingGetter()
    {
        var success = () => JsonSerializer.Serialize(Result.Success());
        var failure = () => JsonSerializer.Serialize(Result.Failure(Failed));

        success.Should().Throw<NotSupportedException>().WithMessage("*not wire types*Error*");
        failure.Should().Throw<NotSupportedException>().WithMessage("*not wire types*ErrorJsonConverter*");
    }

    [Fact]
    public void Serialize_TypedResult_FailsWithAClearNotSupportedMessage()
    {
        var success = () => JsonSerializer.Serialize(Result.Success(42));
        var failure = () => JsonSerializer.Serialize(Result.Failure<string>(Failed));
        var nested = () => JsonSerializer.Serialize(new { Outcome = Result.Success("x") });

        success.Should().Throw<NotSupportedException>().WithMessage("*not wire types*");
        failure.Should().Throw<NotSupportedException>().WithMessage("*not wire types*");
        nested.Should().Throw<NotSupportedException>().WithMessage("*not wire types*");
    }

    [Fact]
    public void Deserialize_Result_FailsWithAClearNotSupportedMessage()
    {
        var plain = () => JsonSerializer.Deserialize<Result>("{}");
        var typed = () => JsonSerializer.Deserialize<Result<int>>("{}");

        plain.Should().Throw<NotSupportedException>().WithMessage("*not wire types*");
        typed.Should().Throw<NotSupportedException>().WithMessage("*not wire types*");
    }

    [Fact]
    public void Factory_OnlyHandlesTheClosedResultTypes()
    {
        var factory = new NonWireResultConverterFactory();

        factory.CanConvert(typeof(Result<int>)).Should().BeTrue();
        factory.CanConvert(typeof(Result)).Should().BeFalse();
        factory.CanConvert(typeof(List<int>)).Should().BeFalse();
        factory.CanConvert(typeof(int)).Should().BeFalse();
    }

    [Fact]
    public void ACallerConverterRegisteredOnTheOptions_StillWins()
    {
        JsonSerializer.Serialize(Result.Success(), s_customOptions).Should().Be("\"custom\"");
    }

    [Fact]
    public void Error_StillSerializesWithoutTheConverterRegistered_AsBefore()
    {
        var json = JsonSerializer.Serialize(Failed);

        json.Should().Contain("\"Code\":\"atya.test.failed\"");
    }

    private sealed class ErrorOnlyResultConverter : System.Text.Json.Serialization.JsonConverter<Result>
    {
        public override Result Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => Result.Success();

        public override void Write(Utf8JsonWriter writer, Result value, JsonSerializerOptions options) => writer.WriteStringValue("custom");
    }
}
