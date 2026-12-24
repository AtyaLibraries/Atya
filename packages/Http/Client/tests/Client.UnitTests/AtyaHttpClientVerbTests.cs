// <copyright file="AtyaHttpClientVerbTests.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Net;
using Atya.Foundation.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Atya.Http.Client.UnitTests;

public sealed class AtyaHttpClientVerbTests
{
    private sealed record Item(int Id, string Name);

    private sealed record Seen(HttpMethod Method, Uri? Uri, string? ContentType, string Body);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (AtyaHttpClient Client, List<Seen> Requests) Create(
        Func<HttpResponseMessage> respond,
        Uri? baseAddress = null)
    {
        var seen = new List<Seen>();
        var handler = new FuncHandler(async (request, cancellationToken) =>
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            seen.Add(new Seen(request.Method, request.RequestUri, request.Content?.Headers.ContentType?.MediaType, body));
            return respond();
        });
        var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = baseAddress };
        return (new AtyaHttpClient(http, Options.Create(new AtyaHttpClientOptions()), NullLogger<AtyaHttpClient>.Instance), seen);
    }

    private static HttpResponseMessage Ok(string json = """{"id":7,"name":"seven"}""") =>
        new(HttpStatusCode.OK) { Content = Make.Json(json) };

    // ---- GET ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task GetJsonAsync_Deserializes_TheBody_ForAStringAndAUri()
    {
        var (client, requests) = Create(() => Ok());

        var fromString = await client.GetJsonAsync<Item>("https://example.test/items/7", Ct);
        var fromUri = await client.GetJsonAsync<Item>(new Uri("https://example.test/items/7"), Ct);

        fromString.Value.Should().Be(new Item(7, "seven"));
        fromUri.Value.Should().Be(new Item(7, "seven"));
        requests.Should().OnlyContain(r => r.Method == HttpMethod.Get && r.Body.Length == 0);
    }

    [Fact]
    public async Task RelativeUris_AreResolvedAgainstTheBaseAddress_AndTheErrorTargetKeepsIt()
    {
        var (client, requests) = Create(
            () => new HttpResponseMessage(HttpStatusCode.NotFound),
            new Uri("https://api.example.test/v1/"));

        var result = await client.GetJsonAsync<Item>("items/7", Ct);

        requests.Single().Uri!.ToString().Should().Be("https://api.example.test/v1/items/7");
        result.Error.Kind.Should().Be(ErrorKind.NotFound);
        result.Error.Target.Should().Be("https://api.example.test/v1/items/7");
    }

    [Fact]
    public async Task GetJsonAsync_NonSuccess_IsAFailureResult_NotAnException()
    {
        var (client, _) = Create(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        var result = await client.GetJsonAsync<Item>("https://example.test/items/7", Ct);

        result.IsFailure.Should().BeTrue();
        result.Error.Kind.Should().Be(ErrorKind.Unavailable);
    }

    // ---- bodies: POST, PUT, PATCH -----------------------------------------------------------------------

    public static TheoryData<string> Verbs => ["POST", "PUT", "PATCH"];

    private static Task<Result> Command(AtyaHttpClient client, string verb, string uri, Item body, CancellationToken ct) => verb switch
    {
        "POST" => client.PostAsync(uri, body, ct),
        "PUT" => client.PutAsync(uri, body, ct),
        _ => client.PatchAsync(uri, body, ct),
    };

    private static Task<Result> CommandUri(AtyaHttpClient client, string verb, Uri uri, Item body, CancellationToken ct) => verb switch
    {
        "POST" => client.PostAsync(uri, body, ct),
        "PUT" => client.PutAsync(uri, body, ct),
        _ => client.PatchAsync(uri, body, ct),
    };

    private static Task<Result<Item>> Json(AtyaHttpClient client, string verb, string uri, Item body, CancellationToken ct) => verb switch
    {
        "POST" => client.PostJsonAsync<Item, Item>(uri, body, ct),
        "PUT" => client.PutJsonAsync<Item, Item>(uri, body, ct),
        _ => client.PatchJsonAsync<Item, Item>(uri, body, ct),
    };

    private static Task<Result<Item>> JsonUri(AtyaHttpClient client, string verb, Uri uri, Item body, CancellationToken ct) => verb switch
    {
        "POST" => client.PostJsonAsync<Item, Item>(uri, body, ct),
        "PUT" => client.PutJsonAsync<Item, Item>(uri, body, ct),
        _ => client.PatchJsonAsync<Item, Item>(uri, body, ct),
    };

    [Theory]
    [MemberData(nameof(Verbs))]
    public async Task Command_SendsAJsonBody_WithTheRightMethod_AndIgnoresTheResponseBody(string verb)
    {
        var (client, requests) = Create(() => new HttpResponseMessage(HttpStatusCode.NoContent));

        var byString = await Command(client, verb, "https://example.test/items", new Item(1, "one"), Ct);
        var byUri = await CommandUri(client, verb, new Uri("https://example.test/items"), new Item(1, "one"), Ct);

        byString.IsSuccess.Should().BeTrue();
        byUri.IsSuccess.Should().BeTrue();
        requests.Should().HaveCount(2);
        requests.Should().OnlyContain(r => r.Method.Method == verb && r.ContentType == "application/json");
        requests.Should().OnlyContain(r => r.Body.Contains("\"Name\":\"one\"") || r.Body.Contains("\"name\":\"one\""));
    }

    [Theory]
    [MemberData(nameof(Verbs))]
    public async Task Command_NonSuccess_IsAFailureResult(string verb)
    {
        var (client, _) = Create(() => new HttpResponseMessage(HttpStatusCode.Conflict));

        var result = await Command(client, verb, "https://example.test/items", new Item(1, "one"), Ct);

        result.Error.Kind.Should().Be(ErrorKind.Conflict);
    }

    [Theory]
    [MemberData(nameof(Verbs))]
    public async Task JsonVariant_SendsTheBody_AndDeserializesTheResponse(string verb)
    {
        var (client, requests) = Create(() => Ok());

        var byString = await Json(client, verb, "https://example.test/items", new Item(1, "one"), Ct);
        var byUri = await JsonUri(client, verb, new Uri("https://example.test/items"), new Item(1, "one"), Ct);

        byString.Value.Should().Be(new Item(7, "seven"));
        byUri.Value.Should().Be(new Item(7, "seven"));
        requests.Should().OnlyContain(r => r.Method.Method == verb && r.ContentType == "application/json");
    }

    [Theory]
    [MemberData(nameof(Verbs))]
    public async Task JsonVariant_Failure_And_EmptyBody_AreFailureResults(string verb)
    {
        var (failing, _) = Create(() => new HttpResponseMessage(HttpStatusCode.BadRequest));
        var (empty, _) = Create(() => Ok("null"));

        var failure = await Json(failing, verb, "https://example.test/items", new Item(1, "one"), Ct);
        var nothing = await Json(empty, verb, "https://example.test/items", new Item(1, "one"), Ct);

        failure.Error.Kind.Should().Be(ErrorKind.Validation);
        nothing.Error.Code.Should().Be(AtyaHttpClientErrors.EmptyJsonResponseCode);
    }

    // ---- DELETE -------------------------------------------------------------------------------------------

    [Fact]
    public async Task DeleteAsync_SendsNoBody_AndMapsTheStatus()
    {
        var (ok, okRequests) = Create(() => new HttpResponseMessage(HttpStatusCode.NoContent));
        var (missing, _) = Create(() => new HttpResponseMessage(HttpStatusCode.NotFound));

        var byString = await ok.DeleteAsync("https://example.test/items/7", Ct);
        var byUri = await ok.DeleteAsync(new Uri("https://example.test/items/7"), Ct);
        var failure = await missing.DeleteAsync("https://example.test/items/7", Ct);

        byString.IsSuccess.Should().BeTrue();
        byUri.IsSuccess.Should().BeTrue();
        okRequests.Should().OnlyContain(r => r.Method == HttpMethod.Delete && r.Body.Length == 0);
        failure.Error.Kind.Should().Be(ErrorKind.NotFound);
    }

    // ---- operational failures and cancellation -----------------------------------------------------------

    [Fact]
    public async Task TransportFailures_AndTimeouts_AreFailureResultsOnEveryVerb()
    {
        var down = Make.Client(FuncHandler.Throwing(new HttpRequestException("boom")));
        var slow = Make.Client(FuncHandler.Throwing(new TaskCanceledException("timeout")));

        (await down.GetJsonAsync<Item>("https://example.test/a", Ct)).Error.Kind.Should().Be(ErrorKind.Unavailable);
        (await down.PostAsync("https://example.test/a", new Item(1, "a"), Ct)).Error.Kind.Should().Be(ErrorKind.Unavailable);
        (await down.DeleteAsync("https://example.test/a", Ct)).Error.Kind.Should().Be(ErrorKind.Unavailable);
        (await slow.PutJsonAsync<Item, Item>("https://example.test/a", new Item(1, "a"), Ct)).Error.Kind.Should().Be(ErrorKind.Timeout);
    }

    [Fact]
    public async Task CallerCancellation_StillThrows()
    {
        var (client, _) = Create(() => Ok());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var act = async () => await client.GetJsonAsync<Item>("https://example.test/a", cancelled.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    // ---- argument validation -----------------------------------------------------------------------------

    [Fact]
    public async Task NullAndBlankArguments_AreProgrammerErrors()
    {
        var (client, _) = Create(() => Ok());
        var absolute = new Uri("https://example.test/a");
        var calls = new Func<Task>[]
        {
            () => client.GetJsonAsync<Item>((string)null!, Ct),
            () => client.GetJsonAsync<Item>(" ", Ct),
            () => client.GetJsonAsync<Item>((Uri)null!, Ct),
            () => client.PostAsync((Uri)null!, new Item(1, "a"), Ct),
            () => client.PostAsync(absolute, (Item)null!, Ct),
            () => client.PostJsonAsync<Item, Item>(absolute, null!, Ct),
            () => client.PutAsync(absolute, (Item)null!, Ct),
            () => client.PatchJsonAsync<Item, Item>((Uri)null!, new Item(1, "a"), Ct),
            () => client.DeleteAsync((string)null!, Ct),
            () => client.DeleteAsync((Uri)null!, Ct),
        };

        foreach (var call in calls)
        {
            await call.Should().ThrowAsync<ArgumentException>();
        }
    }

    /// <summary>
    /// ATYA-137: the client keeps Web JSON defaults for its options instead of Atya.Foundation.Serialization defaults. The shared defaults
    /// omit nulls, write enums as strings and refuse numbers sent as strings, each a wire change for existing callers.
    /// </summary>
    [Fact]
    public async Task DefaultJsonOptions_KeepExplicitNulls_NumericEnums_AndTolerantNumberReading()
    {
        var (client, requests) = Create(() => Ok("""{"id":"7","name":"seven"}"""));

        var result = await client.PostJsonAsync<Wire, Item>("https://example.test/items", new Wire("a", DayOfWeek.Friday, null), Ct);

        requests.Single().Body.Should().Be("""{"name":"a","day":5,"note":null}""");
        result.Value.Should().Be(new Item(7, "seven"), "a number sent as a string is still read");
    }

    private sealed record Wire(string Name, DayOfWeek Day, string? Note);
}
