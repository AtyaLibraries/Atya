using System.Text.RegularExpressions;

namespace Atya.Messaging.Outbox;

/// <summary>
/// Redacts and bounds text before it is persisted as a failure description.
/// </summary>
internal static partial class OutboxFailureRedactor
{
    public static string Sanitize(string? text, int maxLength)
    {
        if (string.IsNullOrEmpty(text) || maxLength <= 0)
        {
            return string.Empty;
        }

        // Bound the input first so a 100 KB message cannot make the redaction expensive.
        string bounded = text.Length > maxLength * 8 ? text[..(maxLength * 8)] : text;

        string redacted = Uri().Replace(bounded, "[redacted-uri]");
        redacted = ConnectionStringPair().Replace(redacted, "[redacted-secret]");
        redacted = Bearer().Replace(redacted, "[redacted-secret]");
        redacted = Sql().Replace(redacted, "[redacted-sql]");
        redacted = Whitespace().Replace(redacted, " ").Trim();

        return redacted.Length > maxLength ? redacted[..maxLength] : redacted;
    }

    [GeneratedRegex(@"[A-Za-z][A-Za-z0-9+.\-]*://\S+", RegexOptions.CultureInvariant)]
    private static partial Regex Uri();

    [GeneratedRegex(
        @"\b(?:password|pwd|secret|token|apikey|api[_ ]key|accountkey|sharedaccesskey|sharedaccesssignature|user id|uid|user|server|data source|host|endpoint|initial catalog|database)\s*=\s*[^;\r\n]*",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ConnectionStringPair();

    [GeneratedRegex(@"\bBearer\s+\S+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Bearer();

    [GeneratedRegex(
        @"\b(?:SELECT|INSERT\s+INTO|UPDATE|DELETE\s+FROM|MERGE\s+INTO|EXEC(?:UTE)?|DROP\s+TABLE|ALTER\s+TABLE|CREATE\s+TABLE|TRUNCATE)\b.*",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Sql();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();
}
