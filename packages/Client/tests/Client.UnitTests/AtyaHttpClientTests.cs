// <copyright file="AtyaHttpClientTests.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Net;
using System.Net.Http.Json;
using Atya.Foundation.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Atya.Http.Client.UnitTests;

public sealed class AtyaHttpClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HttpRequestMessage Get(string uri = "https://example.test/items/42") => new(HttpMethod.Get, uri);

    // ---- basics -----------------------------------------------------------------------------------------

    [Fact]
    public async Task SendAsync_Should_Return_Success_For_Success_Status()
    {
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.NoContent));
        using var request = Get();

        (await client.SendAsync(request, Ct)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task SendAsync_Should_Return_Failure_For_NonSuccess_Status_Without_Body()
    {
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.NotFound) { ReasonPhrase = "Missing" });
        using var request = Get();

        var result = await client.SendAsync(request, Ct);

        result.Error.Code.Should().Be(AtyaHttpClientErrors.HttpFailureCode);
        result.Error.Kind.Should().Be(ErrorKind.NotFound);
        result.Error.Target.Should().Be("https://example.test/items/42");
        result.Error.Message.Should().Contain("404");
    }

    [Fact]
    public async Task SendAsync_Should_Map_Problem_Error_Code_And_Message()
    {
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = Make.Problem(409, "Conflict", "The item was changed.", "atya.test.changed"),
        });
        using var request = Get();

        var result = await client.SendAsync(request, Ct);

        result.Error.Code.Should().Be("atya.test.changed");
        result.Error.Kind.Should().Be(ErrorKind.Conflict);
        result.Error.Message.Should().Be("The item was changed.");
    }

    [Fact]
    public async Task SendAsync_Should_Rebuild_Validation_Details_From_The_Dictionary_Errors_Shape()
    {
        var errors = new Dictionary<string, object[]>
        {
            ["email"] = [new { propertyName = "email", message = "Email is required.", errorCode = "atya.test.email_required" }],
            ["name"] = [new { propertyName = "name", message = "Name is too long.", errorCode = "atya.test.name_too_long" }],
        };
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = Make.Problem(400, "Bad Request", "Validation failed.", "atya.test.validation", errors),
        });
        using var request = Get();

        var result = await client.SendAsync(request, Ct);

        result.Error.Kind.Should().Be(ErrorKind.Validation);
        result.Error.Details.Should().HaveCount(2);
        result.Error.Details.Should().ContainEquivalentOf(
            new Error("atya.test.email_required", "Email is required.", "email", kind: ErrorKind.Validation));
        result.Error.Details.Should().ContainEquivalentOf(
            new Error("atya.test.name_too_long", "Name is too long.", "name", kind: ErrorKind.Validation));
    }

    [Fact]
    public async Task SendAsync_Should_Rebuild_Validation_Details_From_The_Array_Errors_Shape()
    {
        var errors = new[] { new { propertyName = "email", message = "Email is required.", errorCode = "atya.test.email_required" } };
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = Make.Problem(400, "Bad Request", "Validation failed.", errors: errors),
        });
        using var request = Get();

        var result = await client.SendAsync(request, Ct);

        result.Error.Details.Should().ContainSingle().Which.Target.Should().Be("email");
    }

    [Fact]
    public async Task SendAsync_Should_Use_Title_When_Detail_Is_Missing_And_A_Default_When_Both_Are()
    {
        var withTitle = Make.Client(new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = Make.Problem(403, "Forbidden") });
        var bare = Make.Client(new HttpResponseMessage(HttpStatusCode.UnprocessableEntity) { Content = Make.Problem(422) });
        using var request = Get();
        using var request2 = Get();

        (await withTitle.SendAsync(request, Ct)).Error.Message.Should().Be("Forbidden");
        var result = await bare.SendAsync(request2, Ct);
        result.Error.Code.Should().Be(AtyaHttpClientErrors.HttpFailureCode);
        result.Error.Message.Should().Be("The upstream service returned problem details.");
    }

    [Fact]
    public async Task SendAsync_Should_Truncate_Remote_Controlled_Text()
    {
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.Conflict) { Content = Make.Problem(409, detail: new string('x', 5000)) });
        using var request = Get();

        (await client.SendAsync(request, Ct)).Error.Message.Should().HaveLength(512);
    }

    [Fact]
    public async Task SendJsonAsync_Should_Return_The_Deserialized_Value()
    {
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new Dto("Ada")) });
        using var request = Get();

        var result = await client.SendJsonAsync<Dto>(request, Ct);

        result.Value.Name.Should().Be("Ada");
    }

    [Theory]
    [InlineData("null")]
    [InlineData("")]
    public async Task SendJsonAsync_Should_Fail_When_The_Success_Body_Has_No_Value(string body)
    {
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.OK) { Content = Make.Json(body) });
        using var request = Get();

        var result = await client.SendJsonAsync<Dto>(request, Ct);

        result.Error.Code.Should().Be(AtyaHttpClientErrors.EmptyJsonResponseCode);
        result.Error.Kind.Should().Be(ErrorKind.Unexpected);
    }

    [Fact]
    public async Task Null_Request_And_Missing_Uri_Throw_Before_Any_Io()
    {
        var sent = false;
        var client = Make.Client(new FuncHandler((_, _) =>
        {
            sent = true;
            return Task.FromResult(new HttpResponseMessage());
        }));
        using var noUri = new HttpRequestMessage();

        await client.Invoking(c => c.SendAsync(null!, Ct)).Should().ThrowAsync<ArgumentNullException>();
        await client.Invoking(c => c.SendJsonAsync<Dto>(null!, Ct)).Should().ThrowAsync<ArgumentNullException>();
        await client.Invoking(c => c.SendAsync(noUri, Ct)).Should().ThrowAsync<InvalidOperationException>();
        sent.Should().BeFalse();
    }

    [Fact]
    public void Constructor_Should_Reject_Null_Arguments()
    {
        using var handler = new StubHttpMessageHandler(new HttpResponseMessage());
        using var http = new HttpClient(handler);
        var options = Options.Create(new AtyaHttpClientOptions());

        new Func<AtyaHttpClient>(() => new AtyaHttpClient(null!, options, NullLogger<AtyaHttpClient>.Instance)).Should().Throw<ArgumentNullException>();
        new Func<AtyaHttpClient>(() => new AtyaHttpClient(http, null!, NullLogger<AtyaHttpClient>.Instance)).Should().Throw<ArgumentNullException>();
        new Func<AtyaHttpClient>(() => new AtyaHttpClient(http, options, null!)).Should().Throw<ArgumentNullException>();
    }

    // ---- exception boundary ---------------------------------------------------------------------------

    [Theory]
    [InlineData(HttpRequestError.ConnectionError)]
    [InlineData(HttpRequestError.NameResolutionError)]
    [InlineData(HttpRequestError.SecureConnectionError)]
    [InlineData(HttpRequestError.ProxyTunnelError)]
    [InlineData(HttpRequestError.Unknown)]
    public async Task Transport_Exceptions_Become_Unavailable_Failures_Without_Leaking_Text(HttpRequestError error)
    {
        var client = Make.Client(FuncHandler.Throwing(new HttpRequestException(error, "secret-host-detail")));
        using var request = Get();

        var json = await client.SendJsonAsync<Dto>(request, Ct);
        using var request2 = Get();
        var plain = await client.SendAsync(request2, Ct);

        foreach (var failure in new[] { json.Error, plain.Error })
        {
            failure.Code.Should().Be(AtyaHttpClientErrors.TransportFailureCode);
            failure.Kind.Should().Be(ErrorKind.Unavailable);
            failure.Message.Should().NotContain("secret").And.NotContain(nameof(HttpRequestException));
        }
    }

    [Fact]
    public async Task Timeout_With_A_Live_Token_Becomes_A_Timeout_Failure()
    {
        var client = Make.Client(FuncHandler.Throwing(new TaskCanceledException("secret", new TimeoutException())));
        using var request = Get();

        var result = await client.SendAsync(request, Ct);

        result.Error.Code.Should().Be(AtyaHttpClientErrors.TimeoutCode);
        result.Error.Kind.Should().Be(ErrorKind.Timeout);
        result.Error.Message.Should().NotContain("secret");
    }

    [Fact]
    public async Task HttpClient_Timeout_Is_Reported_As_A_Timeout_Failure()
    {
        var client = Make.Client(
            new FuncHandler(async (_, token) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(30), token);
                return new HttpResponseMessage();
            }),
            timeout: TimeSpan.FromMilliseconds(50));
        using var request = Get();

        var result = await client.SendAsync(request, Ct);

        result.Error.Code.Should().Be(AtyaHttpClientErrors.TimeoutCode);
    }

    [Fact]
    public async Task Caller_Cancellation_Still_Throws()
    {
        using var cts = new CancellationTokenSource();
        var client = Make.Client(new FuncHandler(async (_, token) =>
        {
            await cts.CancelAsync();
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return new HttpResponseMessage();
        }));
        using var request = Get();

        await client.Invoking(c => c.SendAsync(request, cts.Token)).Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task IOException_While_Reading_The_Success_Body_Becomes_A_Transport_Failure()
    {
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new FailingContent { Headers = { ContentType = new("application/json") } },
        });
        using var request = Get();

        var result = await client.SendJsonAsync<Dto>(request, Ct);

        result.Error.Code.Should().Be(AtyaHttpClientErrors.TransportFailureCode);
        result.Error.Message.Should().NotContain("secret");
    }

    [Fact]
    public async Task Unexpected_Exceptions_Still_Propagate()
    {
        var client = Make.Client(FuncHandler.Throwing(new InvalidOperationException("bug")));
        using var request = Get();

        await client.Invoking(c => c.SendAsync(request, Ct)).Should().ThrowAsync<InvalidOperationException>().WithMessage("bug");
    }

    // ---- transport status wins --------------------------------------------------------------------------

    [Fact]
    public async Task A_502_Whose_Body_Says_Status_200_Is_Unexpected()
    {
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = Make.Problem(200, "OK", "fine") });
        using var request = Get();

        var result = await client.SendAsync(request, Ct);

        result.Error.Kind.Should().Be(ErrorKind.Unexpected);
        result.Error.Message.Should().Be("fine");
    }

    [Theory]
    [InlineData(429, ErrorKind.TooManyRequests)]
    [InlineData(503, ErrorKind.Unavailable)]
    [InlineData(504, ErrorKind.Timeout)]
    [InlineData(408, ErrorKind.Timeout)]
    [InlineData(500, ErrorKind.Unexpected)]
    [InlineData(418, ErrorKind.Failure)]
    public async Task Status_Table_Decides_The_Kind_With_And_Without_A_Problem_Body(int status, ErrorKind expected)
    {
        var bare = Make.Client(new HttpResponseMessage((HttpStatusCode)status));
        var withBody = Make.Client(new HttpResponseMessage((HttpStatusCode)status) { Content = Make.Problem(status, "T") });
        using var request = Get();
        using var request2 = Get();

        (await bare.SendAsync(request, Ct)).Error.Kind.Should().Be(expected);
        (await withBody.SendAsync(request2, Ct)).Error.Kind.Should().Be(expected);
    }

    [Fact]
    public async Task Status_Kind_Overrides_Apply_On_Top_Of_The_Table()
    {
        var client = Make.Client(
            new HttpResponseMessage(HttpStatusCode.TooManyRequests),
            options => options.StatusKindOverrides[429] = ErrorKind.Failure);
        using var request = Get();

        (await client.SendAsync(request, Ct)).Error.Kind.Should().Be(ErrorKind.Failure);
    }

    // ---- bounds ---------------------------------------------------------------------------------------

    [Fact]
    public async Task A_Declared_Length_Above_The_Bound_Fails_Before_Reading()
    {
        var content = new EndlessContent();
        content.Headers.ContentType = new("application/json");
        content.Headers.ContentLength = 10_000_000;
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        using var request = Get();

        var result = await client.SendJsonAsync<Dto>(request, Ct);

        result.Error.Code.Should().Be(AtyaHttpClientErrors.BodyTooLargeCode);
        content.BytesServed.Should().Be(0);
    }

    [Fact]
    public async Task An_Endless_Chunked_Body_Stops_At_The_Bound()
    {
        var content = new EndlessContent();
        content.Headers.ContentType = new("application/json");
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.OK) { Content = content }, o => o.MaxResponseBodyBytes = 100_000);
        using var request = Get();

        var result = await client.SendJsonAsync<Dto>(request, Ct);

        result.Error.Code.Should().Be(AtyaHttpClientErrors.BodyTooLargeCode);
        result.Error.Kind.Should().Be(ErrorKind.Failure);
        content.BytesServed.Should().BeLessThan(100_000 + 16_384);
    }

    [Fact]
    public async Task An_Oversized_Problem_Body_Is_Ignored_And_The_Transport_Status_Is_Used()
    {
        var content = new EndlessContent();
        content.Headers.ContentType = new("application/problem+json");
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = content }, o => o.MaxProblemBodyBytes = 1024);
        using var request = Get();

        var result = await client.SendAsync(request, Ct);

        result.Error.Code.Should().Be(AtyaHttpClientErrors.HttpFailureCode);
        result.Error.Kind.Should().Be(ErrorKind.Unavailable);
        content.BytesServed.Should().BeLessThan(1024 + 16_384);
    }

    [Fact]
    public async Task A_Payload_Deeper_Than_The_Bound_Is_Malformed()
    {
        var deep = string.Concat(Enumerable.Repeat("[", 100)) + string.Concat(Enumerable.Repeat("]", 100));
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.OK) { Content = Make.Json(deep) });
        using var request = Get();

        var result = await client.SendJsonAsync<object>(request, Ct);

        result.Error.Code.Should().Be(AtyaHttpClientErrors.MalformedPayloadCode);
        result.Error.Kind.Should().Be(ErrorKind.Unexpected);
    }

    [Fact]
    public async Task A_Truncated_Success_Body_Is_Malformed()
    {
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.OK) { Content = Make.Json("{\"name\":\"Ad") });
        using var request = Get();

        (await client.SendJsonAsync<Dto>(request, Ct)).Error.Code.Should().Be(AtyaHttpClientErrors.MalformedPayloadCode);
    }

    // ---- media types --------------------------------------------------------------------------------------

    [Theory]
    [InlineData("text/html")]
    [InlineData("text/plain")]
    [InlineData("application/xml")]
    [InlineData(null)]
    public async Task A_Success_Body_Without_A_Json_Media_Type_Is_An_Unexpected_Content_Type(string? mediaType)
    {
        var content = new StringContent("{\"name\":\"Ada\"}");
        content.Headers.ContentType = mediaType is null ? null : new(mediaType);
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        using var request = Get();

        var result = await client.SendJsonAsync<Dto>(request, Ct);

        result.Error.Code.Should().Be(AtyaHttpClientErrors.UnexpectedContentTypeCode);
        result.Error.Kind.Should().Be(ErrorKind.Unexpected);
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("application/problem+json")]
    [InlineData("application/vnd.acme.v1+json")]
    [InlineData("APPLICATION/JSON")]
    public async Task Json_Media_Types_Are_Accepted_For_Success_And_Problems(string mediaType)
    {
        var ok = Make.Client(new HttpResponseMessage(HttpStatusCode.OK) { Content = Make.Json("{\"name\":\"Ada\"}", mediaType) });
        var problem = Make.Client(new HttpResponseMessage(HttpStatusCode.Conflict) { Content = Make.Json("{\"status\":409,\"detail\":\"kept\",\"errorCode\":\"x.y\"}", mediaType) });
        using var request = Get();
        using var request2 = Get();

        (await ok.SendJsonAsync<Dto>(request, Ct)).Value.Name.Should().Be("Ada");
        var error = (await problem.SendAsync(request2, Ct)).Error;
        error.Code.Should().Be("x.y");
        error.Message.Should().Be("kept");
    }

    [Theory]
    [InlineData("text/html", 502, ErrorKind.Unexpected)]
    [InlineData("text/html", 503, ErrorKind.Unavailable)]
    [InlineData("text/plain", 504, ErrorKind.Timeout)]
    [InlineData(null, 404, ErrorKind.NotFound)]
    public async Task Error_Statuses_With_Non_Json_Bodies_Use_The_Transport_Status(string? mediaType, int status, ErrorKind expected)
    {
        var content = new StringContent("<html>gateway</html>");
        content.Headers.ContentType = mediaType is null ? null : new(mediaType);
        var client = Make.Client(new HttpResponseMessage((HttpStatusCode)status) { Content = content });
        using var request = Get();

        var result = await client.SendAsync(request, Ct);

        result.Error.Code.Should().Be(AtyaHttpClientErrors.HttpFailureCode);
        result.Error.Kind.Should().Be(expected);
    }

    [Fact]
    public async Task A_Malformed_Problem_Body_Falls_Back_To_The_Transport_Status()
    {
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = Make.Json("{not json", "application/problem+json") });
        using var request = Get();

        var result = await client.SendAsync(request, Ct);

        result.Error.Code.Should().Be(AtyaHttpClientErrors.HttpFailureCode);
        result.Error.Kind.Should().Be(ErrorKind.Unexpected);
    }

    // ---- targets ----------------------------------------------------------------------------------------

    [Theory]
    [InlineData("https://user:pass@example.test/items/42?token=abc&x=1#frag", "https://example.test/items/42")]
    [InlineData("https://example.test:8443/a/b?q=1", "https://example.test:8443/a/b")]
    [InlineData("http://example.test/?secret=1", "http://example.test/")]
    public async Task Targets_Never_Contain_Query_User_Info_Or_Fragment(string uri, string expected)
    {
        var client = Make.Client(new HttpResponseMessage(HttpStatusCode.NotFound));
        using var request = Get(uri);

        var error = (await client.SendAsync(request, Ct)).Error;

        error.Target.Should().Be(expected);
        error.Target.Should().NotContain("?").And.NotContain("@").And.NotContain("#");
    }

    [Fact]
    public async Task Origin_Mode_Drops_The_Path_And_Applies_To_Transport_Failures_Too()
    {
        var client = Make.Client(FuncHandler.Throwing(new HttpRequestException("x")), o => o.ErrorTarget = AtyaHttpErrorTarget.Origin);
        using var request = Get("https://user:pw@example.test/items/42?token=1");

        (await client.SendAsync(request, Ct)).Error.Target.Should().Be("https://example.test");
    }

    [Fact]
    public async Task Relative_Uris_Resolve_Against_The_Base_Address()
    {
        using var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/v1/") };
        var client = new AtyaHttpClient(http, Options.Create(new AtyaHttpClientOptions()), NullLogger<AtyaHttpClient>.Instance);
        using var request = new HttpRequestMessage(HttpMethod.Get, "items/42?token=1");

        (await client.SendAsync(request, Ct)).Error.Target.Should().Be("https://api.example.test/v1/items/42");
    }

    [Fact]
    public async Task Serializer_Options_Are_Copied_At_Construction()
    {
        var options = new AtyaHttpClientOptions();
        using var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = Make.Json("{\"Name\":\"Ada\"}") });
        using var http = new HttpClient(handler);
        var client = new AtyaHttpClient(http, Options.Create(options), NullLogger<AtyaHttpClient>.Instance);

        options.JsonSerializerOptions.PropertyNameCaseInsensitive = false;
        using var request = Get();

        (await client.SendJsonAsync<Dto>(request, Ct)).Value.Name.Should().Be("Ada");
    }

    private sealed record Dto(string Name);
}
