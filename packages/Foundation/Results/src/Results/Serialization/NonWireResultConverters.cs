using System.Text.Json;
using System.Text.Json.Serialization;

namespace Atya.Foundation.Results.Serialization;

internal static class NonWireResult
{
    internal const string Message =
        "Result and Result<T> are not wire types and cannot be serialized or deserialized. "
        + "Serialize the success value, or an Error (Atya.Foundation.Results.Serialization.ErrorJsonConverter), "
        + "and rebuild the result on the other side.";
}

/// <summary>Rejects <see cref="Result"/> on the wire with a clear message instead of failing in a throwing getter.</summary>
internal sealed class NonWireResultConverter : JsonConverter<Result>
{
    public override Result Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new NotSupportedException(NonWireResult.Message);

    public override void Write(Utf8JsonWriter writer, Result value, JsonSerializerOptions options) =>
        throw new NotSupportedException(NonWireResult.Message);
}

/// <summary>Creates the rejecting converter for every <see cref="Result{TValue}"/>.</summary>
internal sealed class NonWireResultConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(Result<>);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(NonWireResultConverter<>).MakeGenericType(typeToConvert.GetGenericArguments()[0]))!;
}

internal sealed class NonWireResultConverter<TValue> : JsonConverter<Result<TValue>>
{
    public override Result<TValue> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new NotSupportedException(NonWireResult.Message);

    public override void Write(Utf8JsonWriter writer, Result<TValue> value, JsonSerializerOptions options) =>
        throw new NotSupportedException(NonWireResult.Message);
}
