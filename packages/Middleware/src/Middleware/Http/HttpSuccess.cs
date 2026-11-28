// <copyright file="HttpSuccess.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Collections.Immutable;
using Atya.Foundation.Guards;
using Microsoft.AspNetCore.Http;

namespace Atya.Web.Middleware.Http;

/// <summary>
/// Describes the HTTP shape of a successful <c>Result</c> without a value. Immutable.
/// </summary>
public sealed class HttpSuccess
{
    private readonly int _statusCode;
    private readonly string? _location;
    private readonly ImmutableArray<KeyValuePair<string, string>> _headers;

    private HttpSuccess(int statusCode, string? location, ImmutableArray<KeyValuePair<string, string>> headers)
    {
        _statusCode = statusCode;
        _location = location;
        _headers = headers;
    }

    /// <summary>
    /// Gets 204 No Content, the default.
    /// </summary>
    /// <returns>The success shape.</returns>
    public static HttpSuccess NoContent() => new(StatusCodes.Status204NoContent, null, []);

    /// <summary>
    /// Gets 200 OK with no body.
    /// </summary>
    /// <returns>The success shape.</returns>
    public static HttpSuccess Ok() => new(StatusCodes.Status200OK, null, []);

    /// <summary>
    /// Gets 202 Accepted with no body.
    /// </summary>
    /// <returns>The success shape.</returns>
    public static HttpSuccess Accepted() => new(StatusCodes.Status202Accepted, null, []);

    /// <summary>
    /// Gets 201 Created with a <c>Location</c> header.
    /// </summary>
    /// <param name="location">The location of the created resource.</param>
    /// <returns>The success shape.</returns>
    public static HttpSuccess Created(string location)
    {
        _ = Guard.AgainstNullOrWhiteSpace(location);
        return new(StatusCodes.Status201Created, location, []);
    }

    /// <summary>
    /// Gets 200 OK with the value as the body for a <c>Result&lt;T&gt;</c>.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <returns>The success shape.</returns>
    public static HttpSuccess<T> Ok<T>() => HttpSuccess<T>.CreateOk();

    /// <summary>
    /// Gets 204 No Content for a <c>Result&lt;T&gt;</c>; the value is not written.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <returns>The success shape.</returns>
    public static HttpSuccess<T> NoContent<T>() => HttpSuccess<T>.CreateNoContent();

    /// <summary>
    /// Gets 202 Accepted with the value as the body for a <c>Result&lt;T&gt;</c>.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <returns>The success shape.</returns>
    public static HttpSuccess<T> Accepted<T>() => HttpSuccess<T>.CreateAccepted();

    /// <summary>
    /// Gets 201 Created with the value as the body and a <c>Location</c> header computed from the value.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="location">Computes the location from the value.</param>
    /// <returns>The success shape.</returns>
    public static HttpSuccess<T> Created<T>(Func<T, string> location)
    {
        _ = Guard.AgainstNull(location);
        return HttpSuccess<T>.CreateCreated(location);
    }

    /// <summary>
    /// Returns a copy that also sets a response header.
    /// </summary>
    /// <param name="name">The header name.</param>
    /// <param name="value">The header value.</param>
    /// <returns>A new success shape.</returns>
    public HttpSuccess WithHeader(string name, string value)
    {
        _ = Guard.AgainstNullOrWhiteSpace(name);
        _ = Guard.AgainstNull(value);
        return new(_statusCode, _location, _headers.Add(new KeyValuePair<string, string>(name, value)));
    }

    internal IResult ToResult()
    {
        return new HttpSuccessResult(_statusCode, _location, _headers, body: null);
    }
}
