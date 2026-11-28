// <copyright file="StatusKinds.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using Atya.Foundation.Results;

namespace Atya.Http.Client;

/// <summary>
/// The client-owned table from HTTP status to <see cref="ErrorKind"/>, with caller overrides on top.
/// </summary>
internal sealed class StatusKinds
{
    private readonly Dictionary<int, ErrorKind> _overrides;

    internal StatusKinds(IEnumerable<KeyValuePair<int, ErrorKind>> overrides)
    {
        _overrides = new Dictionary<int, ErrorKind>(overrides);
    }

    internal static StatusKinds Default { get; } = new([]);

    internal ErrorKind Resolve(int statusCode)
    {
        if (_overrides.TryGetValue(statusCode, out var overridden))
        {
            return overridden;
        }

        return statusCode switch
        {
            400 => ErrorKind.Validation,
            401 => ErrorKind.Unauthorized,
            403 => ErrorKind.Forbidden,
            404 => ErrorKind.NotFound,
            408 or 504 => ErrorKind.Timeout,
            409 => ErrorKind.Conflict,
            429 => ErrorKind.TooManyRequests,
            503 => ErrorKind.Unavailable,
            >= 500 => ErrorKind.Unexpected,
            _ => ErrorKind.Failure,
        };
    }
}
