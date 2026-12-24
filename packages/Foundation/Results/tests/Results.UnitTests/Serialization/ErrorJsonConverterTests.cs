using System.Text.Json;
using Atya.Foundation.Results.Serialization;

namespace Atya.Foundation.Results.UnitTests.Serialization;

public sealed class ErrorJsonConverterTests
{
    private static JsonSerializerOptions Options(JsonNamingPolicy? naming = null, int? maxDepth = null)
    {
        var options = new JsonSerializerOptions { PropertyNamingPolicy = naming };
        options.Converters.Add(new ErrorJsonConverter());
        if (maxDepth is not null)
        {
            options.MaxDepth = maxDepth.Value;
        }

        return options;
    }

    private static readonly Error Nested = new(
        "atya.test.validation",
        "Validation failed.",
        target: null,
        details:
        [
            new Error("atya.test.name", "Name is required.", target: "Name", kind: ErrorKind.Validation),
            new Error(
                "atya.test.address",
                "Address is invalid.",
                target: "Address",
                details: [new Error("atya.test.zip", "Zip is invalid.", target: "Address.ZipCode", kind: ErrorKind.Validation)],
                kind: ErrorKind.Validation),
        ],
        kind: ErrorKind.Validation);

    [Fact]
    public void Write_UsesTheNormativeShape_WithFixedCamelCaseNames_EvenWithAPascalCasePolicy()
    {
        var json = JsonSerializer.Serialize(new Error("a.b.c", "Message.", "Order.Line", kind: ErrorKind.NotFound), Options(naming: null));
        var pascalPolicy = JsonSerializer.Serialize(new Error("a.b.c", "Message.", "Order.Line", kind: ErrorKind.NotFound), Options(naming: new UpperCasePolicy()));

        json.Should().Be("""{"code":"a.b.c","message":"Message.","kind":"NotFound","target":"Order.Line"}""");
        pascalPolicy.Should().Be(json, "the property names are fixed and the target value is never renamed");
    }

    [Fact]
    public void Write_OmitsNullTargetAndEmptyDetails()
    {
        var json = JsonSerializer.Serialize(new Error("a.b.c", "Message."), Options());

        json.Should().Be("""{"code":"a.b.c","message":"Message.","kind":"Failure"}""");
    }

    [Fact]
    public void RoundTrip_PreservesEveryFieldAndRecursesThroughDetails()
    {
        var json = JsonSerializer.Serialize(Nested, Options());

        var back = JsonSerializer.Deserialize<Error>(json, Options());

        back.Should().Be(Nested);
        back!.Details[1].Details.Should().ContainSingle().Which.Target.Should().Be("Address.ZipCode");
    }

    [Fact]
    public void Read_IsTolerant_AboutCaseUnknownPropertiesMissingOptionalsAndNumericKinds()
    {
        const string json = """
            { "CODE": "a.b", "Message": "m", "extra": { "deep": [1, 2, {"x": null}] }, "KIND": 2, "details": null, "target": null }
            """;

        var error = JsonSerializer.Deserialize<Error>(json, Options())!;

        error.Code.Should().Be("a.b");
        error.Message.Should().Be("m");
        error.Kind.Should().Be(ErrorKind.NotFound);
        error.Target.Should().BeNull();
        error.Details.Should().BeEmpty();
    }

    [Theory]
    [InlineData("\"conflict\"", ErrorKind.Conflict)]
    [InlineData("\"Timeout\"", ErrorKind.Timeout)]
    [InlineData("9", ErrorKind.TooManyRequests)]
    [InlineData("\"somethingNew\"", ErrorKind.Failure)]
    [InlineData("\"42\"", ErrorKind.Failure)]
    [InlineData("42", ErrorKind.Failure)]
    [InlineData("1.5", ErrorKind.Failure)]
    [InlineData("null", ErrorKind.Failure)]
    [InlineData("true", ErrorKind.Failure)]
    [InlineData("{\"nested\":1}", ErrorKind.Failure)]
    public void Read_Kind_AcceptsNamesAndDefinedNumbers_AndFallsBackToFailureForTheRest(string kindJson, ErrorKind expected)
    {
        var json = "{\"code\":\"a\",\"message\":\"m\",\"kind\":" + kindJson + "}";

        var error = JsonSerializer.Deserialize<Error>(json, Options())!;

        error.Kind.Should().Be(expected);
    }

    [Theory]
    [InlineData("""{"message":"m"}""")]
    [InlineData("""{"code":"a"}""")]
    [InlineData("""{"code":"  ","message":"m"}""")]
    [InlineData("""{"code":"a","message":""}""")]
    [InlineData("""{"code":1,"message":"m"}""")]
    [InlineData("""{"code":"a","message":2}""")]
    [InlineData("""{"code":"a","message":"m","target":5}""")]
    [InlineData("""{"code":"a","message":"m","details":{}}""")]
    [InlineData("""{"code":"a","message":"m","details":[null]}""")]
    [InlineData("""["not","an","object"]""")]
    [InlineData("\"text\"")]
    public void Read_RejectsPayloadsThatBreakTheModel(string json)
    {
        var act = () => JsonSerializer.Deserialize<Error>(json, Options());

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void Read_NullToken_IsNull()
    {
        JsonSerializer.Deserialize<Error>("null", Options()).Should().BeNull();
    }

    [Fact]
    public void Details_AreBoundedByMaxDepth_OnBothSides()
    {
        var deep = new Error("a.0", "m");
        for (var index = 1; index <= 20; index++)
        {
            deep = new Error("a." + index, "m", target: null, details: [deep]);
        }

        var write = () => JsonSerializer.Serialize(deep, Options(maxDepth: 8));
        var read = () => JsonSerializer.Deserialize<Error>(JsonSerializer.Serialize(deep, Options(maxDepth: 128)), Options(maxDepth: 8));

        write.Should().Throw<JsonException>();
        read.Should().Throw<JsonException>();
    }

    [Fact]
    public void Write_NullArguments_Throw()
    {
        var converter = new ErrorJsonConverter();
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);

        var nullValue = () => converter.Write(writer, null!, new JsonSerializerOptions());
        var nullWriter = () => converter.Write(null!, new Error("a", "m"), new JsonSerializerOptions());

        nullValue.Should().Throw<ArgumentNullException>();
        nullWriter.Should().Throw<ArgumentNullException>();
    }

    private sealed class UpperCasePolicy : JsonNamingPolicy
    {
        public override string ConvertName(string name) => name.ToUpperInvariant();
    }
}
