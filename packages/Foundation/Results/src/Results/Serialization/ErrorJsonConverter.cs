using System.Text.Json;
using System.Text.Json.Serialization;

namespace Atya.Foundation.Results.Serialization;

/// <summary>
/// The normative JSON converter for <see cref="Error"/>, a legitimate wire value (<see cref="Result"/> and
/// <see cref="Result{TValue}"/> are not). It is opt-in: register it with
/// <c>options.Converters.Add(new ErrorJsonConverter())</c>.
/// </summary>
/// <remarks>
/// <para>The contract:</para>
/// <list type="bullet">
/// <item><description>Shape: <c>{ "code", "message", "kind", "target", "details" }</c>. The property names are fixed lower camel case on
/// write and do not follow <see cref="JsonSerializerOptions.PropertyNamingPolicy"/>.</description></item>
/// <item><description><c>kind</c> is the <see cref="ErrorKind"/> member name as declared (for example <c>"NotFound"</c>).</description></item>
/// <item><description><c>target</c> is written verbatim, never renamed by a naming policy, and omitted when null. <c>details</c> is omitted when
/// empty.</description></item>
/// <item><description>Details recurse: each element has the same shape. Nesting is bounded by
/// <see cref="JsonSerializerOptions.MaxDepth"/> (64 by default), which the reader and the writer enforce.</description></item>
/// <item><description>Reading is tolerant: property names match case-insensitively, unknown properties are skipped, a missing or null
/// <c>target</c> is null, a missing or null <c>details</c> is empty, and <c>kind</c> accepts the member name (any case) or a defined
/// integer value. An unknown or undefined <c>kind</c> reads as <see cref="ErrorKind.Failure"/> so that a newer producer never
/// breaks an older consumer.</description></item>
/// <item><description>Reading is strict where the model is: a missing, blank or non-string <c>code</c> or <c>message</c> is a
/// <see cref="JsonException"/>, as is a payload that is not an object.</description></item>
/// </list>
/// </remarks>
public sealed class ErrorJsonConverter : JsonConverter<Error>
{
    /// <inheritdoc />
    public override Error? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("An Error must be a JSON object.");
        }

        string? code = null;
        string? message = null;
        string? target = null;
        var kind = ErrorKind.Failure;
        List<Error>? details = null;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                break;
            }

            var name = reader.GetString() ?? string.Empty;
            _ = reader.Read();

            if (string.Equals(name, "code", StringComparison.OrdinalIgnoreCase))
            {
                code = ReadString(ref reader, "code");
            }
            else if (string.Equals(name, "message", StringComparison.OrdinalIgnoreCase))
            {
                message = ReadString(ref reader, "message");
            }
            else if (string.Equals(name, "target", StringComparison.OrdinalIgnoreCase))
            {
                target = reader.TokenType == JsonTokenType.Null ? null : ReadString(ref reader, "target");
            }
            else if (string.Equals(name, "kind", StringComparison.OrdinalIgnoreCase))
            {
                kind = ReadKind(ref reader);
            }
            else if (string.Equals(name, "details", StringComparison.OrdinalIgnoreCase))
            {
                details = ReadDetails(ref reader, options);
            }
            else
            {
                reader.Skip();
            }
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            throw new JsonException("An Error needs a non-blank 'code'.");
        }

        if (string.IsNullOrWhiteSpace(message))
        {
            throw new JsonException("An Error needs a non-blank 'message'.");
        }

        return new Error(code, message, target, details, kind);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Error value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);

        writer.WriteStartObject();
        writer.WriteString("code", value.Code);
        writer.WriteString("message", value.Message);
        writer.WriteString("kind", value.Kind.ToString());

        if (value.Target is not null)
        {
            writer.WriteString("target", value.Target);
        }

        if (value.Details.Count > 0)
        {
            writer.WriteStartArray("details");
            foreach (var detail in value.Details)
            {
                Write(writer, detail, options);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    private static string ReadString(ref Utf8JsonReader reader, string property)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException($"The Error property '{property}' must be a string.");
        }

        return reader.GetString()!;
    }

    private static ErrorKind ReadKind(ref Utf8JsonReader reader)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return Enum.TryParse<ErrorKind>(reader.GetString(), ignoreCase: true, out var named) && Enum.IsDefined(named)
                    ? named
                    : ErrorKind.Failure;
            case JsonTokenType.Number:
                return reader.TryGetInt32(out var number) && Enum.IsDefined(typeof(ErrorKind), number)
                    ? (ErrorKind)number
                    : ErrorKind.Failure;
            case JsonTokenType.Null:
                return ErrorKind.Failure;
            default:
                reader.Skip();
                return ErrorKind.Failure;
        }
    }

    private List<Error>? ReadDetails(ref Utf8JsonReader reader, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("The Error property 'details' must be an array.");
        }

        var details = new List<Error>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            details.Add(Read(ref reader, typeof(Error), options)
                ?? throw new JsonException("An Error detail must not be null."));
        }

        return details;
    }
}
