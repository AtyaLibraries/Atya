// <copyright file="ProblemHttpResult.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using AspNetProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Atya.Web.Middleware.Http;

/// <summary>
/// Writes a mapped problem details object using its runtime type, so derived properties and extensions survive.
/// </summary>
internal sealed class ProblemHttpResult : IResult
{
    private readonly AspNetProblemDetails _problemDetails;

    internal ProblemHttpResult(AspNetProblemDetails problemDetails)
    {
        _problemDetails = problemDetails;
    }

    public Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        httpContext.Response.StatusCode = _problemDetails.Status ?? StatusCodes.Status500InternalServerError;

        var options = httpContext.RequestServices.GetService<IOptions<JsonOptions>>()?.Value.SerializerOptions
            ?? new JsonOptions().SerializerOptions;
        return httpContext.Response.WriteAsJsonAsync(
            _problemDetails,
            _problemDetails.GetType(),
            options,
            "application/problem+json",
            httpContext.RequestAborted);
    }
}
