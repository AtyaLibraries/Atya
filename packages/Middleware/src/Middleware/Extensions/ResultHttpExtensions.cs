// <copyright file="ResultHttpExtensions.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using Atya.Errors.ProblemDetails.Abstractions;
using Atya.Foundation.Guards;
using Atya.Foundation.Results;
using Atya.Web.Middleware.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Atya.Web.Middleware.Extensions;

/// <summary>
/// Converts Results values to HTTP results.
/// </summary>
public static class ResultHttpExtensions
{
    /// <summary>
    /// Converts a <see cref="Result"/> to an HTTP result: 204 on success unless <paramref name="success"/> says otherwise,
    /// otherwise the mapped problem details.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <param name="httpContext">The current HTTP context.</param>
    /// <param name="mapper">An explicit mapper, or <see langword="null"/> to resolve the registered one.</param>
    /// <param name="success">The success shape, or <see langword="null"/> for 204 No Content.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToHttpResult(
        this Result result,
        HttpContext httpContext,
        IResultToProblemDetailsMapper? mapper = null,
        HttpSuccess? success = null)
    {
        Guard.AgainstNull(result);
        Guard.AgainstNull(httpContext);

        return result.IsSuccess
            ? (success ?? HttpSuccess.NoContent()).ToResult()
            : new ProblemHttpResult((mapper ?? ResolveMapper(httpContext)).Map(result, httpContext));
    }

    /// <summary>
    /// Converts a <see cref="Result{TValue}"/> to an HTTP result: 200 with the value on success unless
    /// <paramref name="success"/> says otherwise, otherwise the mapped problem details.
    /// </summary>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="result">The result.</param>
    /// <param name="httpContext">The current HTTP context.</param>
    /// <param name="mapper">An explicit mapper, or <see langword="null"/> to resolve the registered one.</param>
    /// <param name="success">The success shape, or <see langword="null"/> for 200 OK.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToHttpResult<TValue>(
        this Result<TValue> result,
        HttpContext httpContext,
        IResultToProblemDetailsMapper? mapper = null,
        HttpSuccess<TValue>? success = null)
    {
        Guard.AgainstNull(result);
        Guard.AgainstNull(httpContext);

        return result.IsSuccess
            ? (success ?? HttpSuccess.Ok<TValue>()).ToResult(result.Value)
            : new ProblemHttpResult((mapper ?? ResolveMapper(httpContext)).Map(result, httpContext));
    }

    /// <summary>
    /// Converts an <see cref="Error"/> to its mapped problem details HTTP result.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <param name="httpContext">The current HTTP context.</param>
    /// <param name="mapper">An explicit mapper, or <see langword="null"/> to resolve the registered one.</param>
    /// <returns>The HTTP result.</returns>
    public static IResult ToHttpResult(
        this Error error,
        HttpContext httpContext,
        IResultToProblemDetailsMapper? mapper = null)
    {
        Guard.AgainstNull(error);
        Guard.AgainstNull(httpContext);

        return new ProblemHttpResult((mapper ?? ResolveMapper(httpContext)).Map(error, httpContext));
    }

    private static IResultToProblemDetailsMapper ResolveMapper(HttpContext httpContext)
    {
        return httpContext.RequestServices.GetService<IResultToProblemDetailsMapper>()
            ?? throw new InvalidOperationException(
                "IResultToProblemDetailsMapper is not registered. Call AddAtyaWebMiddleware() during service registration.");
    }
}
