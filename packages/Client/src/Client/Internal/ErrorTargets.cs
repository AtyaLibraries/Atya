// <copyright file="ErrorTargets.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

namespace Atya.Http.Client;

/// <summary>
/// Builds the redacted request target used in errors and logs: never query, user info or fragment.
/// </summary>
internal static class ErrorTargets
{
    internal static string? Format(Uri? uri, AtyaHttpErrorTarget mode)
    {
        if (uri is null)
        {
            return null;
        }

        if (!uri.IsAbsoluteUri)
        {
            if (mode == AtyaHttpErrorTarget.Origin)
            {
                return null;
            }

            var text = uri.OriginalString;
            var end = text.IndexOfAny(['?', '#']);
            return end >= 0 ? text[..end] : text;
        }

        var origin = uri.IsDefaultPort
            ? $"{uri.Scheme}://{uri.Host}"
            : $"{uri.Scheme}://{uri.Host}:{uri.Port}";

        return mode == AtyaHttpErrorTarget.Origin ? origin : origin + uri.AbsolutePath;
    }
}
