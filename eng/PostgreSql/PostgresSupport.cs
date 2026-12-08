using System.Data.Common;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Atya.Data.PostgreSql.Internal;

/// <summary>
/// Schema-name validation and script helpers shared by the PostgreSQL adapter packages. This file is compiled into
/// each adapter (a linked source file); it is not a package and adds no public API.
/// </summary>
internal static partial class PostgresSupport
{
    internal const string DefaultSchema = "atya";

    private const string SchemaToken = "__SCHEMA__";

    internal static string ValidateSchema(string schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        if (!SchemaPattern().IsMatch(schema))
        {
            throw new ArgumentException(
                "The schema must be a lower-case PostgreSQL identifier: a letter or underscore followed by up to 62 letters, digits or underscores.",
                nameof(schema));
        }

        return schema;
    }

    internal static string Quote(string schema) => "\"" + ValidateSchema(schema) + "\"";

    internal static string LoadScript(Assembly assembly, string resourceName, string schema)
    {
        string quoted = Quote(schema);
        using Stream stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException("The embedded script '" + resourceName + "' is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace(SchemaToken, quoted, StringComparison.Ordinal);
    }

    internal static async Task ApplyAsync(DbDataSource dataSource, string script, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        await using DbCommand command = dataSource.CreateCommand(script);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static bool IsUniqueViolation(DbException exception) =>
        string.Equals(exception.SqlState, "23505", StringComparison.Ordinal);

    internal static DbParameter Add(DbCommand command, System.Data.DbType type, object? value)
    {
        DbParameter parameter = command.CreateParameter();
        parameter.DbType = type;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
        return parameter;
    }

    internal static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex("^[a-z_][a-z0-9_]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex SchemaPattern();
}
