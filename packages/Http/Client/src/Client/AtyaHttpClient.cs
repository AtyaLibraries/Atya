// <copyright file="AtyaHttpClient.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Text.Json;
using Atya.Foundation.Guards;
using Atya.Foundation.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atya.Http.Client;

/// <summary>
/// Sends HTTP requests and returns Atya <see cref="Result"/> values.
/// Operational failures (transport errors, timeouts, oversized or malformed bodies) are returned as failed results and
/// never thrown. Cancellation by the caller's token still throws <see cref="OperationCanceledException"/>.
/// </summary>
public sealed partial class AtyaHttpClient
{
    private readonly HttpClient _httpClient;
    private readonly AtyaHttpClientOptions _options;
    private readonly JsonSerializerOptions _json;
    private readonly StatusKinds _kinds;
    private readonly ILogger<AtyaHttpClient> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AtyaHttpClient"/> class.
    /// </summary>
    /// <param name="httpClient">The underlying client.</param>
    /// <param name="options">The client options.</param>
    /// <param name="logger">The logger.</param>
    public AtyaHttpClient(HttpClient httpClient, IOptions<AtyaHttpClientOptions> options, ILogger<AtyaHttpClient> logger)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _json = new JsonSerializerOptions(_options.JsonSerializerOptions) { MaxDepth = _options.MaxJsonDepth };
        _json.MakeReadOnly(populateMissingResolver: true);
        _kinds = new StatusKinds(_options.StatusKindOverrides);
    }

    /// <summary>
    /// Sends a request and returns success for a 2xx status, otherwise a failed result.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(request);
        var target = ResolveTarget(request);

        var (response, failure) = await TrySendAsync(request, target, cancellationToken).ConfigureAwait(false);
        if (response is null)
        {
            return Result.Failure(failure!);
        }

        using (response)
        {
            return response.IsSuccessStatusCode
                ? Result.Success()
                : Result.Failure(await CreateErrorAsync(response, target, cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>
    /// Sends a request and deserializes a JSON success body.
    /// </summary>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result<TValue>> SendJsonAsync<TValue>(
        HttpRequestMessage request,
        CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(request);
        var target = ResolveTarget(request);

        var (response, failure) = await TrySendAsync(request, target, cancellationToken).ConfigureAwait(false);
        if (response is null)
        {
            return Result.Failure<TValue>(failure!);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                return Result.Failure<TValue>(await CreateErrorAsync(response, target, cancellationToken).ConfigureAwait(false));
            }

            return await ReadSuccessAsync<TValue>(response, target, cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool IsJson(HttpResponseMessage response)
    {
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (string.IsNullOrWhiteSpace(mediaType))
        {
            return false;
        }

        return string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase) ||
            (mediaType.StartsWith("application/", StringComparison.OrdinalIgnoreCase) &&
                mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase));
    }

    private string? ResolveTarget(HttpRequestMessage request)
    {
        var uri = request.RequestUri;
        if (uri is null && _httpClient.BaseAddress is null)
        {
            throw new InvalidOperationException("The request has no URI and the HttpClient has no BaseAddress.");
        }

        if (uri is { IsAbsoluteUri: false } && _httpClient.BaseAddress is { } baseAddress)
        {
            uri = new Uri(baseAddress, uri);
        }

        return ErrorTargets.Format(uri ?? _httpClient.BaseAddress, _options.ErrorTarget);
    }

    private async Task<(HttpResponseMessage? Response, Error? Failure)> TrySendAsync(
        HttpRequestMessage request,
        string? target,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            return (response, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            AtyaHttpClientLog.Timeout(_logger, ex, target);
            return (null, AtyaHttpClientErrors.Timeout(target));
        }
        catch (HttpRequestException ex)
        {
            AtyaHttpClientLog.TransportFailure(_logger, ex, target);
            return (null, AtyaHttpClientErrors.TransportFailure(target));
        }
    }

    private async Task<Result<TValue>> ReadSuccessAsync<TValue>(
        HttpResponseMessage response,
        string? target,
        CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength != 0 && !IsJson(response))
        {
            return Result.Failure<TValue>(AtyaHttpClientErrors.UnexpectedContentType(target));
        }

        byte[]? body;
        try
        {
            body = await BoundedBody.ReadAsync(response.Content, _options.MaxResponseBodyBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            AtyaHttpClientLog.Timeout(_logger, ex, target);
            return Result.Failure<TValue>(AtyaHttpClientErrors.Timeout(target));
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException)
        {
            AtyaHttpClientLog.TransportFailure(_logger, ex, target);
            return Result.Failure<TValue>(AtyaHttpClientErrors.TransportFailure(target));
        }

        if (body is null)
        {
            AtyaHttpClientLog.BodyTooLarge(_logger, target);
            return Result.Failure<TValue>(AtyaHttpClientErrors.BodyTooLarge(target));
        }

        if (body.Length == 0)
        {
            return Result.Failure<TValue>(AtyaHttpClientErrors.EmptyJsonResponse(target));
        }

        try
        {
            var value = JsonSerializer.Deserialize<TValue>(body, _json);
            return value is null
                ? Result.Failure<TValue>(AtyaHttpClientErrors.EmptyJsonResponse(target))
                : Result.Success(value);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return Result.Failure<TValue>(AtyaHttpClientErrors.MalformedPayload(target));
        }
    }

    private async Task<Error> CreateErrorAsync(HttpResponseMessage response, string? target, CancellationToken cancellationToken)
    {
        var problem = await ReadProblemAsync(response, target, cancellationToken).ConfigureAwait(false);
        return problem is null
            ? AtyaHttpClientErrors.HttpFailure(response.StatusCode, response.ReasonPhrase, target, _kinds)
            : ProblemErrorMapper.Map(problem, response.StatusCode, target, _kinds, _logger);
    }

    private async Task<ProblemDocument?> ReadProblemAsync(HttpResponseMessage response, string? target, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength == 0 || !IsJson(response))
        {
            return null;
        }

        try
        {
            var body = await BoundedBody.ReadAsync(response.Content, _options.MaxProblemBodyBytes, cancellationToken).ConfigureAwait(false);
            return body is null || body.Length == 0 ? null : JsonSerializer.Deserialize<ProblemDocument>(body, _json);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or IOException or HttpRequestException or OperationCanceledException)
        {
            AtyaHttpClientLog.TransportFailure(_logger, ex, target);
            return null;
        }
    }
}
