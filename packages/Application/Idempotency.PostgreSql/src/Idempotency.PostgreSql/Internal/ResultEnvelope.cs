using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Atya.Foundation.Results;

namespace Atya.Application.Idempotency.PostgreSql.Internal;

/// <summary>
/// The stored JSON shape of a result: <c>{"ok":true,"value":...}</c> or <c>{"ok":false,"error":{...}}</c>. The store
/// never serializes <see cref="Result{TValue}"/> itself, because it has no public constructor.
/// </summary>
internal static class ResultEnvelope
{
    internal static string Write<TValue>(Result<TValue> result, JsonSerializerOptions options)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteBoolean("ok", result.IsSuccess);
            if (result.IsSuccess)
            {
                writer.WritePropertyName("value");
                var typeInfo = (JsonTypeInfo<TValue>)options.GetTypeInfo(typeof(TValue));
                JsonSerializer.Serialize(writer, result.Value, typeInfo);
            }
            else
            {
                writer.WritePropertyName("error");
                WriteError(writer, result.Error);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    internal static bool TryRead<TValue>(string json, JsonSerializerOptions options, out Result<TValue>? result)
    {
        result = null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("ok", out JsonElement ok))
            {
                return false;
            }

            if (ok.ValueKind == JsonValueKind.True)
            {
                var typeInfo = (JsonTypeInfo<TValue>)options.GetTypeInfo(typeof(TValue));
                TValue? value = root.TryGetProperty("value", out JsonElement valueElement)
                    ? JsonSerializer.Deserialize(valueElement, typeInfo)
                    : default;
                result = Result.Success(value!);
                return true;
            }

            if (ok.ValueKind == JsonValueKind.False && root.TryGetProperty("error", out JsonElement errorElement))
            {
                result = Result.Failure<TValue>(ReadError(errorElement));
                return true;
            }

            return false;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or NotSupportedException or ArgumentException or KeyNotFoundException)
        {
            return false;
        }
    }

    private static void WriteError(Utf8JsonWriter writer, Error error)
    {
        writer.WriteStartObject();
        writer.WriteString("code", error.Code);
        writer.WriteString("message", error.Message);
        writer.WriteNumber("kind", (int)error.Kind);
        if (error.Target is null)
        {
            writer.WriteNull("target");
        }
        else
        {
            writer.WriteString("target", error.Target);
        }

        writer.WriteStartArray("details");
        foreach (Error detail in error.Details)
        {
            WriteError(writer, detail);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static Error ReadError(JsonElement element)
    {
        string? target = element.TryGetProperty("target", out JsonElement targetElement) && targetElement.ValueKind == JsonValueKind.String
            ? targetElement.GetString()
            : null;
        var details = new List<Error>();
        if (element.TryGetProperty("details", out JsonElement detailsElement) && detailsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement detail in detailsElement.EnumerateArray())
            {
                details.Add(ReadError(detail));
            }
        }

        return new Error(
            element.GetProperty("code").GetString()!,
            element.GetProperty("message").GetString()!,
            target,
            details,
            (ErrorKind)element.GetProperty("kind").GetInt32());
    }
}
