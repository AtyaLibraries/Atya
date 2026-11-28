using System.Text.Json;
using Atya.Governance.Testing.Json;

namespace Atya.Governance.Testing.Contracts;

/// <summary>
/// The golden definition of the validation wire shape: the value of the <c>errors</c> extension member of an Atya
/// problem-details response. It is a JSON object keyed by target whose values are arrays of
/// <c>{ propertyName, message, errorCode }</c> entries. All values are synthetic.
/// </summary>
public static class ValidationWireSchema
{
    /// <summary>
    /// The name of the problem-details extension member that carries the validation errors.
    /// </summary>
    public const string ErrorsMemberName = "errors";

    private const string ResourceName = "Atya.Governance.Testing.Contracts.validation-wire.golden.json";

    private static readonly Lazy<string> s_goldenJson = new(LoadGoldenJson);

    /// <summary>
    /// Gets the golden JSON: the expected value of the <c>errors</c> member for the validation failure used by the
    /// Atya contract tests (three entries on the targets <c>email</c> and <c>age</c>).
    /// </summary>
    public static string GoldenJson => s_goldenJson.Value;

    /// <summary>
    /// Asserts that the <c>errors</c> member of a problem-details response equals <see cref="GoldenJson"/>.
    /// </summary>
    /// <param name="problemJson">The problem-details response body.</param>
    /// <exception cref="InvalidOperationException">The body has no <c>errors</c> member or it differs from the golden JSON.</exception>
    public static void AssertConforms(string problemJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(problemJson);

        using var document = JsonDocument.Parse(problemJson);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty(ErrorsMemberName, out var errors))
        {
            throw new InvalidOperationException("The problem details have no '" + ErrorsMemberName + "' member.");
        }

        JsonAssert.Equal(GoldenJson, errors.GetRawText());
    }

    private static string LoadGoldenJson()
    {
        using var stream = typeof(ValidationWireSchema).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The embedded resource '" + ResourceName + "' is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
