// <copyright file="ProblemErrorMapper.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Net;
using System.Text.Json;
using Atya.Foundation.Results;
using Microsoft.Extensions.Logging;

namespace Atya.Http.Client;

/// <summary>
/// Maps a parsed problem document to an <see cref="Error"/>. The transport status always decides the kind.
/// </summary>
internal static class ProblemErrorMapper
{
    private const string ErrorCodeExtension = "errorCode";
    private const string ErrorsExtension = "errors";
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    internal static Error Map(
        ProblemDocument problem,
        HttpStatusCode transportStatus,
        string? target,
        StatusKinds kinds,
        ILogger logger)
    {
        var status = (int)transportStatus;
        if (problem.Status is { } bodyStatus && bodyStatus != status)
        {
            AtyaHttpClientLog.StatusMismatch(logger, bodyStatus, status, target);
        }

        var code = ReadString(problem, ErrorCodeExtension);
        var errorCode = string.IsNullOrWhiteSpace(code) ? AtyaHttpClientErrors.HttpFailureCode : code;
        var message = !string.IsNullOrWhiteSpace(problem.Detail)
            ? problem.Detail
            : problem.Title ?? "The upstream service returned problem details.";

        return new Error(
            errorCode,
            AtyaHttpClientErrors.Truncate(message),
            target,
            ReadDetails(problem, errorCode),
            kind: kinds.Resolve(status));
    }

    private static string? ReadString(ProblemDocument problem, string name)
    {
        return problem.Extensions is not null &&
            problem.Extensions.TryGetValue(name, out var element) &&
            element.ValueKind == JsonValueKind.String
                ? element.GetString()
                : null;
    }

    private static Error[] ReadDetails(ProblemDocument problem, string fallbackCode)
    {
        if (problem.Extensions is null || !problem.Extensions.TryGetValue(ErrorsExtension, out var element))
        {
            return [];
        }

        var details = new List<Error>();
        try
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in element.EnumerateObject())
                {
                    var items = property.Value.Deserialize<ValidationItem[]>(s_json) ?? [];
                    foreach (var item in items)
                    {
                        details.Add(ToError(item, property.Name, fallbackCode));
                    }
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.Deserialize<ValidationItem[]>(s_json) ?? [])
                {
                    details.Add(ToError(item, string.Empty, fallbackCode));
                }
            }
        }
        catch (JsonException)
        {
            return [];
        }

        return [.. details];
    }

    private static Error ToError(ValidationItem item, string key, string fallbackCode)
    {
        var target = string.IsNullOrWhiteSpace(item.PropertyName) ? key : item.PropertyName;
        var code = string.IsNullOrWhiteSpace(item.ErrorCode) ? fallbackCode : item.ErrorCode;
        return new Error(
            code,
            AtyaHttpClientErrors.Truncate(item.Message ?? string.Empty),
            string.IsNullOrEmpty(target) ? null : target,
            kind: ErrorKind.Validation);
    }
}
