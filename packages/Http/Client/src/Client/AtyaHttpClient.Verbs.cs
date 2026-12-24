// <copyright file="AtyaHttpClient.Verbs.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Net.Http.Json;
using Atya.Foundation.Guards;
using Atya.Foundation.Results;

namespace Atya.Http.Client;

/// <summary>
/// Verb conveniences over <see cref="SendAsync"/> and <see cref="SendJsonAsync{TValue}"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every method builds one request, sends it through the same pipeline and returns a <see cref="Result"/>: transport failures,
/// timeouts and non-success statuses are failure results, never exceptions, exactly as for the raw path. A relative URI is
/// resolved against the <see cref="HttpClient.BaseAddress"/>. Request bodies are serialized with the client's
/// <see cref="AtyaHttpClientOptions.JsonSerializerOptions"/> as <c>application/json</c>. A null argument is a programmer error and
/// throws.
/// </para>
/// <para>
/// The conveniences cover the common cases only: no per-request headers, no content negotiation and no non-JSON bodies. For full
/// control build an <see cref="HttpRequestMessage"/> and call <see cref="SendAsync"/> or <see cref="SendJsonAsync{TValue}"/>, which
/// stay the supported raw path.
/// </para>
/// </remarks>
public sealed partial class AtyaHttpClient
{
    /// <summary>Sends a GET request and deserializes a JSON success body.</summary>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The deserialized value, or the failure.</returns>
    public Task<Result<TValue>> GetJsonAsync<TValue>(string requestUri, CancellationToken cancellationToken = default) =>
        GetJsonAsync<TValue>(ToUri(requestUri), cancellationToken);

    /// <summary>Sends a GET request and deserializes a JSON success body.</summary>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The deserialized value, or the failure.</returns>
    public async Task<Result<TValue>> GetJsonAsync<TValue>(Uri requestUri, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Guard.AgainstNull(requestUri));
        return await SendJsonAsync<TValue>(request, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sends a POST request with a JSON body and ignores the response body.</summary>
    /// <typeparam name="TRequest">The request body type.</typeparam>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="body">The body, serialized as JSON.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the failure.</returns>
    public Task<Result> PostAsync<TRequest>(string requestUri, TRequest body, CancellationToken cancellationToken = default) =>
        SendWithBodyAsync(HttpMethod.Post, ToUri(requestUri), body, cancellationToken);

    /// <summary>Sends a POST request with a JSON body and ignores the response body.</summary>
    /// <typeparam name="TRequest">The request body type.</typeparam>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="body">The body, serialized as JSON.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the failure.</returns>
    public Task<Result> PostAsync<TRequest>(Uri requestUri, TRequest body, CancellationToken cancellationToken = default) =>
        SendWithBodyAsync(HttpMethod.Post, requestUri, body, cancellationToken);

    /// <summary>Sends a POST request with a JSON body and deserializes a JSON success body.</summary>
    /// <typeparam name="TRequest">The request body type.</typeparam>
    /// <typeparam name="TResponse">The response value type.</typeparam>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="body">The body, serialized as JSON.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The deserialized value, or the failure.</returns>
    public Task<Result<TResponse>> PostJsonAsync<TRequest, TResponse>(string requestUri, TRequest body, CancellationToken cancellationToken = default) =>
        SendJsonWithBodyAsync<TRequest, TResponse>(HttpMethod.Post, ToUri(requestUri), body, cancellationToken);

    /// <summary>Sends a POST request with a JSON body and deserializes a JSON success body.</summary>
    /// <typeparam name="TRequest">The request body type.</typeparam>
    /// <typeparam name="TResponse">The response value type.</typeparam>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="body">The body, serialized as JSON.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The deserialized value, or the failure.</returns>
    public Task<Result<TResponse>> PostJsonAsync<TRequest, TResponse>(Uri requestUri, TRequest body, CancellationToken cancellationToken = default) =>
        SendJsonWithBodyAsync<TRequest, TResponse>(HttpMethod.Post, requestUri, body, cancellationToken);

    /// <summary>Sends a PUT request with a JSON body and ignores the response body.</summary>
    /// <typeparam name="TRequest">The request body type.</typeparam>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="body">The body, serialized as JSON.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the failure.</returns>
    public Task<Result> PutAsync<TRequest>(string requestUri, TRequest body, CancellationToken cancellationToken = default) =>
        SendWithBodyAsync(HttpMethod.Put, ToUri(requestUri), body, cancellationToken);

    /// <summary>Sends a PUT request with a JSON body and ignores the response body.</summary>
    /// <typeparam name="TRequest">The request body type.</typeparam>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="body">The body, serialized as JSON.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the failure.</returns>
    public Task<Result> PutAsync<TRequest>(Uri requestUri, TRequest body, CancellationToken cancellationToken = default) =>
        SendWithBodyAsync(HttpMethod.Put, requestUri, body, cancellationToken);

    /// <summary>Sends a PUT request with a JSON body and deserializes a JSON success body.</summary>
    /// <typeparam name="TRequest">The request body type.</typeparam>
    /// <typeparam name="TResponse">The response value type.</typeparam>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="body">The body, serialized as JSON.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The deserialized value, or the failure.</returns>
    public Task<Result<TResponse>> PutJsonAsync<TRequest, TResponse>(string requestUri, TRequest body, CancellationToken cancellationToken = default) =>
        SendJsonWithBodyAsync<TRequest, TResponse>(HttpMethod.Put, ToUri(requestUri), body, cancellationToken);

    /// <summary>Sends a PUT request with a JSON body and deserializes a JSON success body.</summary>
    /// <typeparam name="TRequest">The request body type.</typeparam>
    /// <typeparam name="TResponse">The response value type.</typeparam>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="body">The body, serialized as JSON.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The deserialized value, or the failure.</returns>
    public Task<Result<TResponse>> PutJsonAsync<TRequest, TResponse>(Uri requestUri, TRequest body, CancellationToken cancellationToken = default) =>
        SendJsonWithBodyAsync<TRequest, TResponse>(HttpMethod.Put, requestUri, body, cancellationToken);

    /// <summary>Sends a PATCH request with a JSON body and ignores the response body.</summary>
    /// <typeparam name="TRequest">The request body type.</typeparam>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="body">The body, serialized as JSON.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the failure.</returns>
    public Task<Result> PatchAsync<TRequest>(string requestUri, TRequest body, CancellationToken cancellationToken = default) =>
        SendWithBodyAsync(HttpMethod.Patch, ToUri(requestUri), body, cancellationToken);

    /// <summary>Sends a PATCH request with a JSON body and ignores the response body.</summary>
    /// <typeparam name="TRequest">The request body type.</typeparam>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="body">The body, serialized as JSON.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the failure.</returns>
    public Task<Result> PatchAsync<TRequest>(Uri requestUri, TRequest body, CancellationToken cancellationToken = default) =>
        SendWithBodyAsync(HttpMethod.Patch, requestUri, body, cancellationToken);

    /// <summary>Sends a PATCH request with a JSON body and deserializes a JSON success body.</summary>
    /// <typeparam name="TRequest">The request body type.</typeparam>
    /// <typeparam name="TResponse">The response value type.</typeparam>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="body">The body, serialized as JSON.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The deserialized value, or the failure.</returns>
    public Task<Result<TResponse>> PatchJsonAsync<TRequest, TResponse>(string requestUri, TRequest body, CancellationToken cancellationToken = default) =>
        SendJsonWithBodyAsync<TRequest, TResponse>(HttpMethod.Patch, ToUri(requestUri), body, cancellationToken);

    /// <summary>Sends a PATCH request with a JSON body and deserializes a JSON success body.</summary>
    /// <typeparam name="TRequest">The request body type.</typeparam>
    /// <typeparam name="TResponse">The response value type.</typeparam>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="body">The body, serialized as JSON.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The deserialized value, or the failure.</returns>
    public Task<Result<TResponse>> PatchJsonAsync<TRequest, TResponse>(Uri requestUri, TRequest body, CancellationToken cancellationToken = default) =>
        SendJsonWithBodyAsync<TRequest, TResponse>(HttpMethod.Patch, requestUri, body, cancellationToken);

    /// <summary>Sends a DELETE request and ignores the response body.</summary>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the failure.</returns>
    public Task<Result> DeleteAsync(string requestUri, CancellationToken cancellationToken = default) =>
        DeleteAsync(ToUri(requestUri), cancellationToken);

    /// <summary>Sends a DELETE request and ignores the response body.</summary>
    /// <param name="requestUri">The absolute URI, or one relative to the base address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the failure.</returns>
    public async Task<Result> DeleteAsync(Uri requestUri, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, Guard.AgainstNull(requestUri));
        return await SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private static Uri ToUri(string requestUri)
    {
        return new Uri(Guard.AgainstNullOrWhiteSpace(requestUri), UriKind.RelativeOrAbsolute);
    }

    private async Task<Result> SendWithBodyAsync<TRequest>(HttpMethod method, Uri requestUri, TRequest body, CancellationToken cancellationToken)
    {
        using var request = CreateJsonRequest(method, requestUri, body);
        return await SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<TResponse>> SendJsonWithBodyAsync<TRequest, TResponse>(
        HttpMethod method,
        Uri requestUri,
        TRequest body,
        CancellationToken cancellationToken)
    {
        using var request = CreateJsonRequest(method, requestUri, body);
        return await SendJsonAsync<TResponse>(request, cancellationToken).ConfigureAwait(false);
    }

    private HttpRequestMessage CreateJsonRequest<TRequest>(HttpMethod method, Uri requestUri, TRequest body)
    {
        Guard.AgainstNull(requestUri);
        ArgumentNullException.ThrowIfNull(body);

        return new HttpRequestMessage(method, requestUri)
        {
            Content = JsonContent.Create(body, mediaType: null, options: _json),
        };
    }
}
