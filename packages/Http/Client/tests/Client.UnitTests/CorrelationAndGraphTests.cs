// <copyright file="CorrelationAndGraphTests.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atya.Diagnostics.Tracing.Correlation;
using Atya.Errors.Exceptions;
using Atya.Errors.ProblemDetails.Mappings;
using Atya.Errors.ProblemDetails.Options;
using Atya.Foundation.Results;
using Atya.Web.Middleware.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using AspNetProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Atya.Http.Client.UnitTests;

public sealed class CorrelationAndGraphTests
{
    private const string Header = "X-Correlation-ID";
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- handler unit tests -----------------------------------------------------------------------------

    [Fact]
    public async Task Handler_Adds_The_Id_From_The_Carrier_When_The_Request_Has_None()
    {
        var (handler, stub) = CreateHandler();
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/");

        using (CorrelationContext.Push("carrier-1"))
        {
            await invoker.SendAsync(request, Ct);
        }

        stub.LastRequest!.Headers.GetValues(Header).Should().ContainSingle("carrier-1");
    }

    [Fact]
    public async Task Handler_Falls_Back_To_The_Accessor_When_No_Carrier_Is_Set()
    {
        var (handler, stub) = CreateHandler(o => o.CorrelationIdAccessor = () => "accessor-1");
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/");

        await invoker.SendAsync(request, Ct);

        stub.LastRequest!.Headers.GetValues(Header).Should().ContainSingle("accessor-1");
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("bad value")]
    [InlineData("line\r\nbreak")]
    public async Task Handler_Omits_Blank_Or_Invalid_Ids(string id)
    {
        var (handler, stub) = CreateHandler(o => o.CorrelationIdAccessor = () => id);
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/");

        await invoker.SendAsync(request, Ct);
        using var request2 = new HttpRequestMessage(HttpMethod.Get, "https://example.test/");
        await invoker.SendAsync(request2, Ct);

        stub.LastRequest!.Headers.Contains(Header).Should().BeFalse();
    }

    [Fact]
    public async Task Handler_Never_Replaces_An_Existing_Header()
    {
        var (handler, stub) = CreateHandler();
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/");
        request.Headers.Add(Header, "existing");

        using (CorrelationContext.Push("carrier"))
        {
            await invoker.SendAsync(request, Ct);
        }

        stub.LastRequest!.Headers.GetValues(Header).Should().ContainSingle("existing");
    }

    [Fact]
    public async Task Handler_Does_Not_Add_Baggage()
    {
        var (handler, stub) = CreateHandler();
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/");

        using (CorrelationContext.Push("carrier"))
        {
            await invoker.SendAsync(request, Ct);
        }

        stub.LastRequest!.Headers.Contains("baggage").Should().BeFalse();
    }

    [Fact]
    public void Constructor_Rejects_Null_Arguments()
    {
        new Func<CorrelationPropagationHandler>(() => new CorrelationPropagationHandler(null!, NullLogger<CorrelationPropagationHandler>.Instance))
            .Should().Throw<ArgumentNullException>();
        new Func<CorrelationPropagationHandler>(() => new CorrelationPropagationHandler(Options.Create(new AtyaHttpClientOptions()), null!))
            .Should().Throw<ArgumentNullException>();
    }

    // ---- two services end to end ------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Valid_Id_Reaches_Every_Hop_With_And_Without_An_Activity(bool withActivity)
    {
        var logsB = new ScopeCapture();
        var observed = new Observed();
        await using var world = await StartWorldAsync(logsB, observed, withActivity: withActivity);

        var response = await world.CallAsync("valid-id-1");

        response.Headers.GetValues(Header).Single().Should().Be("valid-id-1");
        observed.RequestId.Should().Be("valid-id-1");
        observed.ResponseId.Should().Be("valid-id-1");
        observed.SawBaggage.Should().BeFalse("the id travels in a header, never in Activity baggage");
        logsB.Values("CorrelationId").Should().ContainSingle().Which.Should().Be("valid-id-1");
        world.ActivityTagSeenByA.Should().Be(withActivity ? "valid-id-1" : null);
    }

    [Fact]
    public async Task Invalid_Inbound_Id_Is_Replaced_Consistently_Everywhere()
    {
        var logsB = new ScopeCapture();
        var observed = new Observed();
        await using var world = await StartWorldAsync(logsB, observed);

        var response = await world.CallAsync("bad value with spaces");

        var generated = response.Headers.GetValues(Header).Single();
        generated.Should().HaveLength(32);
        observed.RequestId.Should().Be(generated);
        observed.ResponseId.Should().Be(generated);
        logsB.Values("CorrelationId").Should().ContainSingle().Which.Should().Be(generated);
    }

    [Fact]
    public async Task Renaming_The_Header_In_Both_Services_Changes_Nothing_Else()
    {
        var logsB = new ScopeCapture();
        var observed = new Observed { HeaderName = "X-Req-Id" };
        await using var world = await StartWorldAsync(logsB, observed, headerName: "X-Req-Id");

        var response = await world.CallAsync("renamed-1", "X-Req-Id");

        response.Headers.GetValues("X-Req-Id").Single().Should().Be("renamed-1");
        observed.RequestId.Should().Be("renamed-1");
        observed.ResponseId.Should().Be("renamed-1");
        logsB.Values("CorrelationId").Should().ContainSingle().Which.Should().Be("renamed-1");
    }

    [Fact]
    public async Task Untrusted_Inbound_Ids_Can_Be_Ignored()
    {
        var logsB = new ScopeCapture();
        var observed = new Observed();
        await using var world = await StartWorldAsync(logsB, observed, acceptInbound: false);

        var response = await world.CallAsync("valid-but-untrusted");

        response.Headers.GetValues(Header).Single().Should().NotBe("valid-but-untrusted");
        observed.RequestId.Should().Be(response.Headers.GetValues(Header).Single());
    }

    [Fact]
    public async Task The_Header_Is_Also_Present_On_The_Downstream_Error_Response()
    {
        var logsB = new ScopeCapture();
        var observed = new Observed();
        await using var world = await StartWorldAsync(logsB, observed);

        var response = await world.CallAsync("err-1", path: "/call-down");

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        observed.ResponseId.Should().Be("err-1");
        observed.ResponseStatus.Should().Be(503);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("kind").GetString().Should().Be(nameof(ErrorKind.Unavailable));
    }

    // ---- parity with the server --------------------------------------------------------------------------

    public static TheoryData<ErrorKind> ErrorKinds { get; } =
    [
        ErrorKind.Validation,
        ErrorKind.Failure,
        ErrorKind.NotFound,
        ErrorKind.Conflict,
        ErrorKind.Unauthorized,
        ErrorKind.Forbidden,
        ErrorKind.Unexpected,
        ErrorKind.TooManyRequests,
        ErrorKind.Unavailable,
        ErrorKind.Timeout,
    ];

    [Theory]
    [MemberData(nameof(ErrorKinds))]
    public async Task Server_Emitted_Problems_Parse_To_The_Same_Kind_Code_And_Details(ErrorKind kind)
    {
        var error = new Error(
            "orders.broken",
            "Something is wrong.",
            "order",
            [new Error("orders.line", "Line is invalid.", "lines[0]", kind: ErrorKind.Validation)],
            kind: kind);
        var problem = DefaultResultToProblemDetailsMapper.Create(new AtyaProblemDetailsOptions()).Map(error, new DefaultHttpContext());

        var result = await ClientParsesAsync(problem);

        result.Error.Kind.Should().Be(kind);
        var serverCarriesCode = problem.Extensions.ContainsKey("errorCode");
        result.Error.Code.Should().Be(serverCarriesCode ? error.Code : AtyaHttpClientErrors.HttpFailureCode);
        if (problem.Extensions.ContainsKey("errors"))
        {
            result.Error.Details.Should().Contain(detail => detail.Code == "orders.line");
        }
        else
        {
            result.Error.Details.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Exception_Path_Problems_Parse_Too()
    {
        var problem = DefaultExceptionToProblemDetailsMapper.Create(new AtyaProblemDetailsOptions())
            .Map(new NotFoundException("Order 7 was not found."), new DefaultHttpContext());

        var result = await ClientParsesAsync(problem);

        result.Error.Kind.Should().Be(ErrorKind.NotFound);
        result.Error.Message.Should().Be("Order 7 was not found.");
    }

    // ---- restore graph ------------------------------------------------------------------------------------

    [Fact]
    public void The_Client_Project_Graph_Has_No_AspNetCore_Framework_Reference_And_No_ProblemDetails_Package()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && (!Directory.Exists(Path.Combine(directory.FullName, "src")) || !Directory.Exists(Path.Combine(directory.FullName, "tests"))))
        {
            directory = directory.Parent;
        }

        directory.Should().NotBeNull();
        using var assets = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory!.FullName, "src", "Client", "obj", "project.assets.json")));

        var libraries = assets.RootElement.GetProperty("libraries").EnumerateObject().Select(p => p.Name).ToArray();
        libraries.Should().NotContain(name => name.StartsWith("Atya.Errors.ProblemDetails/", StringComparison.OrdinalIgnoreCase));
        libraries.Should().NotContain(name => name.StartsWith("Microsoft.AspNetCore.", StringComparison.OrdinalIgnoreCase));

        foreach (var framework in assets.RootElement.GetProperty("project").GetProperty("frameworks").EnumerateObject())
        {
            var references = framework.Value.TryGetProperty("frameworkReferences", out var element)
                ? element.EnumerateObject().Select(p => p.Name).ToArray()
                : [];
            references.Should().NotContain(name => name.Contains("AspNetCore", StringComparison.OrdinalIgnoreCase));
        }

        typeof(AtyaHttpClient).Assembly.GetReferencedAssemblies()
            .Select(name => name.Name)
            .Should().NotContain(name => name!.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal))
            .And.NotContain("Atya.Errors.ProblemDetails");
    }

    [Fact]
    public void Source_Should_Not_Contain_The_Correlation_Header_Literal()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && (!Directory.Exists(Path.Combine(directory.FullName, "src")) || !Directory.Exists(Path.Combine(directory.FullName, "tests"))))
        {
            directory = directory.Parent;
        }

        directory.Should().NotBeNull();

        var offenders = Directory
            .EnumerateFiles(Path.Combine(directory!.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => File.ReadAllText(path).Contains(Header, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        offenders.Should().BeEmpty("the correlation header name is owned by Atya.Diagnostics.Tracing");
    }

    // ---- helpers ------------------------------------------------------------------------------------------

    private static (CorrelationPropagationHandler Handler, StubHttpMessageHandler Stub) CreateHandler(Action<AtyaHttpClientOptions>? configure = null)
    {
        var options = new AtyaHttpClientOptions();
        configure?.Invoke(options);
        var stub = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK));
        var handler = new CorrelationPropagationHandler(Options.Create(options), NullLogger<CorrelationPropagationHandler>.Instance)
        {
            InnerHandler = stub,
        };
        return (handler, stub);
    }

    private static async Task<Result> ClientParsesAsync(AspNetProblemDetails problem)
    {
        var json = JsonSerializer.Serialize(problem, WebJson);
        var status = (HttpStatusCode)problem.Status!.Value;
        var client = Make.Client(new HttpResponseMessage(status) { Content = Make.Json(json, "application/problem+json") });
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/x");
        return await client.SendAsync(request, Ct);
    }

    private static async Task<World> StartWorldAsync(
        ScopeCapture logsB,
        Observed observed,
        string? headerName = null,
        bool acceptInbound = true,
        bool withActivity = false)
    {
        var hostB = await new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.ConfigureServices(services =>
                {
                    services.AddLogging(b => b.AddProvider(logsB));
                    services.AddAtyaWebMiddleware(o =>
                    {
                        if (headerName is not null)
                        {
                            o.CorrelationIdHeaderName = headerName;
                        }
                    });
                });
                web.Configure(app =>
                {
                    app.UseAtyaWebMiddleware();
                    app.Run(async context =>
                    {
                        observed.SawBaggage |= context.Request.Headers.ContainsKey("baggage");
                        if (context.Request.Path.Value == "/down")
                        {
                            await new Error("down", "down", kind: ErrorKind.Unavailable).ToHttpResult(context).ExecuteAsync(context);
                            return;
                        }

                        context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("b").Log(LogLevel.Information, 0, "hello", null, static (m, _) => m);
                        await context.Response.WriteAsJsonAsync(new { ok = true }, Ct);
                    });
                });
            })
            .StartAsync(Ct);

        string? tagSeenByA = null;
        var world = new World { HostB = hostB, Listener = new ActivitySourceHolder(withActivity) };

        var hostA = await new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.ConfigureServices(services =>
                {
                    services.AddAtyaWebMiddleware(o =>
                    {
                        o.AcceptInboundCorrelationId = _ => acceptInbound;
                        if (headerName is not null)
                        {
                            o.CorrelationIdHeaderName = headerName;
                        }
                    });
                    services.AddAtyaHttpClient(o =>
                    {
                        if (headerName is not null)
                        {
                            o.CorrelationIdHeaderName = headerName;
                        }
                    })
                        .ConfigurePrimaryHttpMessageHandler(() => hostB.GetTestServer().CreateHandler())
                        .AddHttpMessageHandler(() => new ObservingHandler(observed));
                });
                web.Configure(app =>
                {
                    app.Use(async (context, next) =>
                    {
                        using var activity = ActivitySourceHolder.Start(withActivity);
                        await next(context);
                    });
                    app.UseAtyaWebMiddleware();
                    app.Run(async context =>
                    {
                        tagSeenByA = Activity.Current?.GetTagItem("correlation.id") as string;
                        world.ActivityTagSeenByA = tagSeenByA;
                        var client = context.RequestServices.GetRequiredService<AtyaHttpClient>();
                        var path = context.Request.Path.Value == "/call-down" ? "/down" : "/echo";
                        using var request = new HttpRequestMessage(HttpMethod.Get, "http://b.test" + path);
                        var result = await client.SendAsync(request, Ct);
                        if (result.IsSuccess)
                        {
                            await context.Response.WriteAsJsonAsync(new { ok = true }, Ct);
                        }
                        else
                        {
                            context.Response.StatusCode = result.Error.Kind == ErrorKind.Unavailable ? 503 : 500;
                            await context.Response.WriteAsJsonAsync(new { kind = result.Error.Kind.ToString() }, Ct);
                        }
                    });
                });
            })
            .StartAsync(Ct);

        world.HostA = hostA;
        return world;
    }

    private sealed class World : IAsyncDisposable
    {
        internal required IHost HostB { get; init; }

        internal required ActivitySourceHolder Listener { get; init; }

        internal IHost? HostA { get; set; }

        internal string? ActivityTagSeenByA { get; set; }

        internal async Task<HttpResponseMessage> CallAsync(string id, string headerName = Header, string path = "/call")
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.TryAddWithoutValidation(headerName, id);
            return await HostA!.GetTestClient().SendAsync(request, Ct);
        }

        public async ValueTask DisposeAsync()
        {
            HostA?.Dispose();
            HostB.Dispose();
            Listener.Dispose();
            await Task.CompletedTask;
        }
    }

    private sealed class Observed
    {
        internal string HeaderName { get; init; } = Header;

        internal string? RequestId { get; set; }

        internal string? ResponseId { get; set; }

        internal int ResponseStatus { get; set; }

        internal bool SawBaggage { get; set; }
    }

    private sealed class ObservingHandler(Observed observed) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            observed.RequestId = request.Headers.TryGetValues(observed.HeaderName, out var requestValues) ? requestValues.Single() : null;
            observed.SawBaggage |= request.Headers.Contains("baggage");
            var response = await base.SendAsync(request, cancellationToken);
            observed.ResponseId = response.Headers.TryGetValues(observed.HeaderName, out var responseValues) ? responseValues.Single() : null;
            observed.ResponseStatus = (int)response.StatusCode;
            return response;
        }
    }

    private sealed class ActivitySourceHolder : IDisposable
    {
        private static readonly ActivitySource Source = new("Atya.Http.Client.Tests");
        private readonly ActivityListener? _listener;

        internal ActivitySourceHolder(bool enabled)
        {
            if (!enabled)
            {
                return;
            }

            _listener = new ActivityListener
            {
                ShouldListenTo = s => s.Name == "Atya.Http.Client.Tests",
                Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
            };
            ActivitySource.AddActivityListener(_listener);
        }

        internal static Activity? Start(bool enabled) => enabled ? Source.StartActivity("a") : null;

        public void Dispose() => _listener?.Dispose();
    }

    private sealed class ScopeCapture : ILoggerProvider, ISupportExternalScope
    {
        private readonly List<Dictionary<string, string?>> _snapshots = [];
        private IExternalScopeProvider? _scopes;

        internal IEnumerable<string?> Values(string key) =>
            _snapshots.Where(s => s.ContainsKey(key)).Select(s => s[key]);

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

        public ILogger CreateLogger(string categoryName) => new Capture(this);

        public void Dispose()
        {
        }

        private sealed class Capture(ScopeCapture owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (formatter(state, exception) != "hello")
                {
                    return;
                }

                var snapshot = new Dictionary<string, string?>();
                owner._scopes?.ForEachScope(
                    (scope, _) =>
                    {
                        if (scope is IEnumerable<KeyValuePair<string, object?>> pairs)
                        {
                            foreach (var pair in pairs)
                            {
                                snapshot[pair.Key] = pair.Value?.ToString();
                            }
                        }
                    },
                    0);
                owner._snapshots.Add(snapshot);
            }
        }
    }
}
