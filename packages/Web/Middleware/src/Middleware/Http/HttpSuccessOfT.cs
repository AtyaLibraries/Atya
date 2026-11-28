// <copyright file="HttpSuccessOfT.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Collections.Immutable;
using Atya.Foundation.Guards;
using Microsoft.AspNetCore.Http;

namespace Atya.Web.Middleware.Http;

/// <summary>
/// Describes the HTTP shape of a successful <c>Result&lt;T&gt;</c>. Immutable.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
public sealed class HttpSuccess<T>
{
    private readonly int _statusCode;
    private readonly bool _hasBody;
    private readonly Func<T, string>? _location;
    private readonly ImmutableArray<KeyValuePair<string, Func<T, string>>> _headers;

    private HttpSuccess(
        int statusCode,
        bool hasBody,
        Func<T, string>? location,
        ImmutableArray<KeyValuePair<string, Func<T, string>>> headers)
    {
        _statusCode = statusCode;
        _hasBody = hasBody;
        _location = location;
        _headers = headers;
    }

    /// <summary>
    /// Returns a copy that also sets a fixed response header.
    /// </summary>
    /// <param name="name">The header name.</param>
    /// <param name="value">The header value.</param>
    /// <returns>A new success shape.</returns>
    public HttpSuccess<T> WithHeader(string name, string value)
    {
        _ = Guard.AgainstNull(value);
        return WithHeader(name, _ => value);
    }

    /// <summary>
    /// Returns a copy that also sets a response header computed from the value.
    /// </summary>
    /// <param name="name">The header name.</param>
    /// <param name="value">Computes the header value.</param>
    /// <returns>A new success shape.</returns>
    public HttpSuccess<T> WithHeader(string name, Func<T, string> value)
    {
        _ = Guard.AgainstNullOrWhiteSpace(name);
        _ = Guard.AgainstNull(value);
        return new(_statusCode, _hasBody, _location, _headers.Add(new KeyValuePair<string, Func<T, string>>(name, value)));
    }

    /// <summary>
    /// Gets 200 OK with the value as the body, the default.
    /// </summary>
    /// <returns>The success shape.</returns>
    internal static HttpSuccess<T> CreateOk() => new(StatusCodes.Status200OK, true, null, []);

    /// <summary>
    /// Gets 204 No Content; the value is not written.
    /// </summary>
    /// <returns>The success shape.</returns>
    internal static HttpSuccess<T> CreateNoContent() => new(StatusCodes.Status204NoContent, false, null, []);

    /// <summary>
    /// Gets 202 Accepted with the value as the body.
    /// </summary>
    /// <returns>The success shape.</returns>
    internal static HttpSuccess<T> CreateAccepted() => new(StatusCodes.Status202Accepted, true, null, []);

    /// <summary>
    /// Gets 201 Created with the value as the body and a <c>Location</c> header.
    /// </summary>
    /// <param name="location">Computes the location from the value.</param>
    /// <returns>The success shape.</returns>
    internal static HttpSuccess<T> CreateCreated(Func<T, string> location)
    {
        return new(StatusCodes.Status201Created, true, location, []);
    }

    internal IResult ToResult(T value)
    {
        var headers = _headers
            .Select(header => new KeyValuePair<string, string>(header.Key, header.Value(value)))
            .ToImmutableArray();

        return new HttpSuccessResult(_statusCode, _location?.Invoke(value), headers, _hasBody ? new BodyBox(value) : null);
    }
}
