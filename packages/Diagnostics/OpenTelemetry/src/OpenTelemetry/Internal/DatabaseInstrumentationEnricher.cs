// <copyright file="DatabaseInstrumentationEnricher.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>
using System.Data;
using System.Diagnostics;
using Atya.Diagnostics.OpenTelemetry.Options;
using Atya.Foundation.Guards;

namespace Atya.Diagnostics.OpenTelemetry.Internal;

internal static class DatabaseInstrumentationEnricher
{
    private const string DbQueryTextAttribute = "db.query.text";
    private const string LegacyDbStatementAttribute = "db.statement";

    public static void EnrichWithSqlCommandText(
        Activity activity,
        object command,
        DatabaseInstrumentationOptions? options = null,
        Func<string, string?>? redactor = null)
    {
        _ = Guard.AgainstNull(activity);
        _ = Guard.AgainstNull(command);

        if (command is IDbCommand databaseCommand)
        {
            EnrichWithSqlText(activity, databaseCommand.CommandText, options, redactor);
        }
    }

    public static void EnrichWithSqlText(
        Activity activity,
        string? commandText,
        DatabaseInstrumentationOptions? options = null,
        Func<string, string?>? redactor = null)
    {
        _ = Guard.AgainstNull(activity);

        if (string.IsNullOrWhiteSpace(commandText))
        {
            return;
        }

        if (redactor is not null)
        {
            try
            {
                commandText = redactor(commandText);
            }
#pragma warning disable CA1031 // A failing redaction hook must never leak the unredacted statement or break the request.
            catch (Exception)
#pragma warning restore CA1031
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(commandText))
            {
                return;
            }
        }

        _ = activity.SetTag(DbQueryTextAttribute, commandText);
        if (options?.EmitLegacyStatementAttribute == true)
        {
            _ = activity.SetTag(LegacyDbStatementAttribute, commandText);
        }
    }
}
