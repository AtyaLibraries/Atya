// <copyright file="AtyaHttpClientErrors.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Net;
using Atya.Foundation.Results;

namespace Atya.Http.Client;

/// <summary>
/// Stable error codes and factories for HTTP client failures. No factory exposes exception text.
/// </summary>
public static class AtyaHttpClientErrors
{
    /// <summary>
    /// The error code for a non-success HTTP status without usable problem details.
    /// </summary>
    public const string HttpFailureCode = "atya.http.client.http_failure";

    /// <summary>
    /// The error code for a success response without a JSON value.
    /// </summary>
    public const string EmptyJsonResponseCode = "atya.http.client.empty_json_response";

    /// <summary>
    /// The error code for DNS, socket, TLS, proxy and body-read failures.
    /// </summary>
    public const string TransportFailureCode = "atya.http.client.transport_failure";

    /// <summary>
    /// The error code for a request that timed out.
    /// </summary>
    public const string TimeoutCode = "atya.http.client.timeout";

    /// <summary>
    /// The error code for a body larger than the configured bound.
    /// </summary>
    public const string BodyTooLargeCode = "atya.http.client.body_too_large";

    /// <summary>
    /// The error code for a success body that is not valid JSON for the requested type.
    /// </summary>
    public const string MalformedPayloadCode = "atya.http.client.malformed_payload";

    /// <summary>
    /// The error code for a success body whose media type is not JSON.
    /// </summary>
    public const string UnexpectedContentTypeCode = "atya.http.client.unexpected_content_type";

    /// <summary>
    /// Creates an HTTP failure error from a status code alone.
    /// </summary>
    /// <param name="statusCode">The HTTP status code.</param>
    /// <param name="reasonPhrase">The reason phrase, if any.</param>
    /// <param name="requestUri">The request URI; only origin and path are kept.</param>
    /// <returns>The error.</returns>
    public static Error HttpFailure(HttpStatusCode statusCode, string? reasonPhrase = null, Uri? requestUri = null)
    {
        return HttpFailure(statusCode, reasonPhrase, ErrorTargets.Format(requestUri, AtyaHttpErrorTarget.OriginAndPath), StatusKinds.Default);
    }

    /// <summary>
    /// Creates the error for a success response without a JSON value.
    /// </summary>
    /// <param name="requestUri">The request URI; only origin and path are kept.</param>
    /// <returns>The error.</returns>
    public static Error EmptyJsonResponse(Uri? requestUri = null)
    {
        return EmptyJsonResponse(ErrorTargets.Format(requestUri, AtyaHttpErrorTarget.OriginAndPath));
    }

    /// <summary>
    /// Creates the error for a transport failure.
    /// </summary>
    /// <param name="requestUri">The request URI; only origin and path are kept.</param>
    /// <returns>The error.</returns>
    public static Error TransportFailure(Uri? requestUri = null)
    {
        return TransportFailure(ErrorTargets.Format(requestUri, AtyaHttpErrorTarget.OriginAndPath));
    }

    /// <summary>
    /// Creates the error for a timeout.
    /// </summary>
    /// <param name="requestUri">The request URI; only origin and path are kept.</param>
    /// <returns>The error.</returns>
    public static Error Timeout(Uri? requestUri = null)
    {
        return Timeout(ErrorTargets.Format(requestUri, AtyaHttpErrorTarget.OriginAndPath));
    }

    /// <summary>
    /// Creates the error for a body larger than the configured bound.
    /// </summary>
    /// <param name="requestUri">The request URI; only origin and path are kept.</param>
    /// <returns>The error.</returns>
    public static Error BodyTooLarge(Uri? requestUri = null)
    {
        return BodyTooLarge(ErrorTargets.Format(requestUri, AtyaHttpErrorTarget.OriginAndPath));
    }

    internal static Error HttpFailure(HttpStatusCode statusCode, string? reasonPhrase, string? target, StatusKinds kinds)
    {
        var status = (int)statusCode;
        var message = string.IsNullOrWhiteSpace(reasonPhrase)
            ? $"HTTP request failed with status code {status}."
            : $"HTTP request failed with status code {status}: {Truncate(reasonPhrase)}.";

        return new Error(HttpFailureCode, message, target, kind: kinds.Resolve(status));
    }

    internal static Error EmptyJsonResponse(string? target)
    {
        return new Error(
            EmptyJsonResponseCode,
            "HTTP response succeeded but did not contain a JSON value.",
            target,
            kind: ErrorKind.Unexpected);
    }

    internal static Error TransportFailure(string? target)
    {
        return new Error(
            TransportFailureCode,
            "The HTTP request could not be completed because of a transport failure.",
            target,
            kind: ErrorKind.Unavailable);
    }

    internal static Error Timeout(string? target)
    {
        return new Error(TimeoutCode, "The HTTP request timed out.", target, kind: ErrorKind.Timeout);
    }

    internal static Error BodyTooLarge(string? target)
    {
        return new Error(
            BodyTooLargeCode,
            "The HTTP response body is larger than the configured limit.",
            target,
            kind: ErrorKind.Failure);
    }

    internal static Error MalformedPayload(string? target)
    {
        return new Error(
            MalformedPayloadCode,
            "The HTTP response body is not valid JSON for the requested type.",
            target,
            kind: ErrorKind.Unexpected);
    }

    internal static Error UnexpectedContentType(string? target)
    {
        return new Error(
            UnexpectedContentTypeCode,
            "The HTTP response did not have a JSON media type.",
            target,
            kind: ErrorKind.Unexpected);
    }

    internal static string Truncate(string value)
    {
        return value.Length <= 512 ? value : value[..512];
    }
}
