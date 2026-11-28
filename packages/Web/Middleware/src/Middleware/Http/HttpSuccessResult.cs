// <copyright file="HttpSuccessResult.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Collections.Immutable;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Atya.Web.Middleware.Http;

internal sealed class HttpSuccessResult : IResult
{
    private readonly int _statusCode;
    private readonly string? _location;
    private readonly ImmutableArray<KeyValuePair<string, string>> _headers;
    private readonly BodyBox? _body;

    internal HttpSuccessResult(
        int statusCode,
        string? location,
        ImmutableArray<KeyValuePair<string, string>> headers,
        BodyBox? body)
    {
        _statusCode = statusCode;
        _location = location;
        _headers = headers;
        _body = body;
    }

    public Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var response = httpContext.Response;
        response.StatusCode = _statusCode;

        if (_location is not null)
        {
            response.Headers[HeaderNames.Location] = _location;
        }

        foreach (var header in _headers)
        {
            response.Headers[header.Key] = header.Value;
        }

        if (_body is null)
        {
            return Task.CompletedTask;
        }

        var options = httpContext.RequestServices.GetService<IOptions<JsonOptions>>()?.Value.SerializerOptions
            ?? new JsonOptions().SerializerOptions;
        return response.WriteAsJsonAsync(_body.Value, _body.Value?.GetType() ?? typeof(object), options, contentType: null, httpContext.RequestAborted);
    }
}
