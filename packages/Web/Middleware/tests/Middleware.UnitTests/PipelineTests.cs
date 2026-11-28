// <copyright file="PipelineTests.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atya.Diagnostics.Tracing.Correlation;
using Atya.Errors.ProblemDetails.Abstractions;
using Atya.Errors.ProblemDetails.Options;
using Atya.Foundation.Results;
using Atya.Web.Middleware.Correlation;
using Atya.Web.Middleware.Extensions;
using Atya.Web.Middleware.Http;
using Atya.Web.Middleware.Options;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AspNetProblemDetails = Microsoft.AspNetCore.Mvc.ProblemDetails;

namespace Atya.Web.Middleware.UnitTests;

public sealed class PipelineTests
{
    private const string Header = "X-Correlation-ID";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- derived problem shape ------------------------------------------------------------------------

    [Fact]
    public async Task Derived_Problem_Details_From_A_Custom_Mapper_Round_Trip_With_Extra_Properties()
    {
        using var host = await StartAsync(
            app => app.Run(context => new Error("c", "m", kind: ErrorKind.Failure).ToHttpResult(context).ExecuteAsync(context)),
            services => services.AddSingleton<IResultToProblemDetailsMapper>(new DerivedMapper()));

        var response = await host.GetTestClient().GetAsync("/", Ct);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        json.GetProperty("title").GetString().Should().Be("Derived");
        json.GetProperty("orderId").GetInt32().Should().Be(42);
        json.GetProperty("custom").GetString().Should().Be("ext");
    }

    // ---- success policy -------------------------------------------------------------------------------

    [Fact]
    public async Task Defaults_Still_Return_204_For_Result_And_200_With_Body_For_Result_Of_T()
    {
        using var host = await StartAsync(app => app.Run(context => context.Request.Path.Value == "/typed"
            ? Result.Success(new Customer(7)).ToHttpResult(context).ExecuteAsync(context)
            : Result.Success().ToHttpResult(context).ExecuteAsync(context)));
        var client = host.GetTestClient();

        var plain = await client.GetAsync("/plain", Ct);
        var typed = await client.GetAsync("/typed", Ct);

        plain.StatusCode.Should().Be(HttpStatusCode.NoContent);
        typed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await typed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetInt32().Should().Be(7);
    }

    [Fact]
    public async Task Created_Returns_201_With_Location_Body_And_Custom_Header()
    {
        using var host = await StartAsync(app => app.Run(context =>
            Result.Success(new Customer(7))
                .ToHttpResult(
                    context,
                    success: HttpSuccess.Created<Customer>(c => $"/customers/{c.Id}").WithHeader("X-Etag", c => $"v{c.Id}"))
                .ExecuteAsync(context)));

        var response = await host.GetTestClient().GetAsync("/", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location!.OriginalString.Should().Be("/customers/7");
        response.Headers.GetValues("X-Etag").Should().ContainSingle("v7");
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetInt32().Should().Be(7);
    }

    [Fact]
    public async Task Result_Without_Value_Supports_Created_Accepted_And_Headers()
    {
        using var host = await StartAsync(app => app.Run(context => context.Request.Path.Value == "/accepted"
            ? Result.Success().ToHttpResult(context, success: HttpSuccess.Accepted().WithHeader("X-Job", "1")).ExecuteAsync(context)
            : Result.Success().ToHttpResult(context, success: HttpSuccess.Created("/things/1")).ExecuteAsync(context)));
        var client = host.GetTestClient();

        var accepted = await client.GetAsync("/accepted", Ct);
        var created = await client.GetAsync("/created", Ct);

        accepted.StatusCode.Should().Be(HttpStatusCode.Accepted);
        accepted.Headers.GetValues("X-Job").Should().ContainSingle("1");
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        created.Headers.Location!.OriginalString.Should().Be("/things/1");
    }

    [Fact]
    public async Task Typed_Success_Can_Be_204_Without_A_Body()
    {
        using var host = await StartAsync(app => app.Run(context =>
            Result.Success(new Customer(1)).ToHttpResult(context, success: HttpSuccess.NoContent<Customer>()).ExecuteAsync(context)));

        var response = await host.GetTestClient().GetAsync("/", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await response.Content.ReadAsStringAsync(Ct)).Should().BeEmpty();
    }

    // ---- correlation header on every response ---------------------------------------------------------

    [Theory]
    [InlineData("/ok", 200)]
    [InlineData("/notfound", 404)]
    [InlineData("/unavailable", 503)]
    [InlineData("/timeout", 504)]
    [InlineData("/throw", 500)]
    public async Task Header_Is_Present_On_Every_Response_And_Matches_Body_And_Feature(string path, int status)
    {
        string? featureId = null;
        using var host = await StartAsync(app => app.Run(context =>
        {
            featureId = context.Features.Get<AtyaCorrelationIdFeature>()!.CorrelationId;
            return context.Request.Path.Value switch
            {
                "/ok" => Results.Ok("fine").ExecuteAsync(context),
                "/notfound" => new Error("c", "m", kind: ErrorKind.NotFound).ToHttpResult(context).ExecuteAsync(context),
                "/unavailable" => new Error("c", "m", kind: ErrorKind.Unavailable).ToHttpResult(context).ExecuteAsync(context),
                "/timeout" => new Error("c", "m", kind: ErrorKind.Timeout).ToHttpResult(context).ExecuteAsync(context),
                _ => throw new InvalidOperationException("boom"),
            };
        }));
        var client = host.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(Header, "caller-1");

        var response = await client.SendAsync(request, Ct);

        ((int)response.StatusCode).Should().Be(status);
        response.Headers.GetValues(Header).Should().ContainSingle("caller-1");
        featureId.Should().Be("caller-1");
        if (status != 200)
        {
            var json = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
            json.GetProperty("correlationId").GetString().Should().Be("caller-1");
        }
    }

    [Fact]
    public async Task Generated_Id_Is_Written_On_The_500_Response_And_Equals_The_Body()
    {
        using var host = await StartAsync(app => app.Run(_ => throw new InvalidOperationException("boom")));

        var response = await host.GetTestClient().GetAsync("/", Ct);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        var header = response.Headers.GetValues(Header).Single();
        header.Should().HaveLength(32);
        json.GetProperty("correlationId").GetString().Should().Be(header);
    }

    // ---- inbound policy -------------------------------------------------------------------------------

    [Theory]
    [InlineData("bad value with spaces")]
    [InlineData("semi;colon")]
    public async Task Invalid_Inbound_Ids_Are_Replaced_Consistently(string inbound)
    {
        string? seenByHandler = null;
        using var host = await StartAsync(app => app.Run(context =>
        {
            seenByHandler = CorrelationContext.Current;
            return Task.CompletedTask;
        }));
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.TryAddWithoutValidation(Header, inbound);

        var response = await host.GetTestClient().SendAsync(request, Ct);

        var header = response.Headers.GetValues(Header).Single();
        header.Should().NotBe(inbound).And.HaveLength(32);
        seenByHandler.Should().Be(header);
    }

    [Fact]
    public async Task Oversized_And_Multi_Valued_Inbound_Ids_Are_Replaced_And_Exact_Max_Is_Kept()
    {
        using var host = await StartAsync(app => app.Run(_ => Task.CompletedTask));
        var client = host.GetTestClient();
        var max = new string('a', 128);

        var tooLong = await Send(client, new string('a', 129));
        var kept = await Send(client, max);
        using var multi = new HttpRequestMessage(HttpMethod.Get, "/");
        multi.Headers.TryAddWithoutValidation(Header, ["one", "two"]);
        var multiResponse = await client.SendAsync(multi, Ct);

        tooLong.Headers.GetValues(Header).Single().Should().HaveLength(32);
        kept.Headers.GetValues(Header).Single().Should().Be(max);
        multiResponse.Headers.GetValues(Header).Single().Should().NotBe("one").And.NotBe("two").And.HaveLength(32);
    }

    [Fact]
    public async Task AcceptInboundCorrelationId_False_Ignores_A_Valid_Header()
    {
        using var host = await StartAsync(
            app => app.Run(_ => Task.CompletedTask),
            configureMiddleware: o => o.AcceptInboundCorrelationId = _ => false);

        var response = await Send(host.GetTestClient(), "valid-id");

        response.Headers.GetValues(Header).Single().Should().NotBe("valid-id").And.HaveLength(32);
    }

    [Fact]
    public async Task Custom_Header_Name_Replaces_The_Default_Only()
    {
        using var host = await StartAsync(
            app => app.Run(_ => Task.CompletedTask),
            configureMiddleware: o => o.CorrelationIdHeaderName = "X-Request-Id");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("X-Request-Id", "renamed-1");
        request.Headers.Add(Header, "ignored");

        var response = await host.GetTestClient().SendAsync(request, Ct);

        response.Headers.GetValues("X-Request-Id").Should().ContainSingle("renamed-1");
        response.Headers.Contains(Header).Should().BeFalse();
    }

    // ---- scope / activity / carrier -------------------------------------------------------------------

    [Fact]
    public async Task Id_Reaches_The_Log_Scope_And_The_Carrier_Without_Any_Activity()
    {
        var logs = new CapturingLoggerProvider();
        string? carrier = null;
        using var host = await StartAsync(
            app => app.Run(context =>
            {
                carrier = CorrelationContext.Current;
                context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("test").Log(LogLevel.Information, 0, "hello", null, static (message, _) => message);
                return Task.CompletedTask;
            }),
            services => services.AddLogging(b => b.AddProvider(logs)));

        Activity.Current.Should().BeNull();
        var response = await Send(host.GetTestClient(), "scope-1");

        response.Headers.GetValues(Header).Single().Should().Be("scope-1");
        carrier.Should().Be("scope-1");
        logs.Snapshots.Should().ContainSingle().Which.Should().Contain("CorrelationId", "scope-1");
        CorrelationContext.Current.Should().BeNull("the carrier is restored after the request");
    }

    [Fact]
    public async Task Activity_Gets_The_Tag_And_Gets_No_Baggage()
    {
        using var source = new ActivitySource("Atya.Web.Middleware.Tests");
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == "Atya.Web.Middleware.Tests",
            Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(listener);
        object? tag = null;
        var baggageCount = -1;
        using var host = await StartAsync(
            app => app.Run(_ =>
            {
                tag = Activity.Current?.GetTagItem("correlation.id");
                baggageCount = Activity.Current?.Baggage.Count() ?? -1;
                return Task.CompletedTask;
            }),
            beforeMiddleware: app => app.Use(async (context, next) =>
            {
                using var activity = source.StartActivity("request");
                await next(context);
            }));

        await Send(host.GetTestClient(), "tag-1");

        tag.Should().Be("tag-1");
        baggageCount.Should().Be(0);
    }

    [Fact]
    public async Task Response_TraceId_Equals_Activity_TraceId_And_The_Logging_Scope_TraceId()
    {
        using var source = new ActivitySource("Atya.Web.Middleware.Tests2");
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == "Atya.Web.Middleware.Tests2",
            Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(listener);
        var logs = new CapturingLoggerProvider();
        string? activityTraceId = null;
        using var host = await StartAsync(
            app => app.Run(context =>
            {
                activityTraceId = Activity.Current!.TraceId.ToString();
                context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("test").Log(LogLevel.Information, 0, "hello", null, static (message, _) => message);
                return new Error("c", "m", kind: ErrorKind.Failure).ToHttpResult(context).ExecuteAsync(context);
            }),
            services => services.AddLogging(b =>
            {
                b.AddProvider(logs);
                b.Configure(o => o.ActivityTrackingOptions = ActivityTrackingOptions.TraceId);
            }),
            beforeMiddleware: app => app.Use(async (context, next) =>
            {
                using var activity = new Activity("request");
                activity.SetIdFormat(ActivityIdFormat.W3C);
                activity.Start();
                await next(context);
            }));

        var response = await host.GetTestClient().GetAsync("/", Ct);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

        activityTraceId.Should().NotBeNullOrEmpty();
        json.GetProperty("traceId").GetString().Should().Be(activityTraceId);
        logs.Snapshots.Should().ContainSingle().Which.Should().Contain("TraceId", activityTraceId);
    }

    // ---- registration ---------------------------------------------------------------------------------

    [Fact]
    public async Task UseAtyaWebMiddleware_Twice_Produces_A_Single_Correlation_Scope()
    {
        var logs = new CapturingLoggerProvider();
        using var host = await StartAsync(
            app => app.Run(context =>
            {
                context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("test").Log(LogLevel.Information, 0, "hello", null, static (message, _) => message);
                return Task.CompletedTask;
            }),
            services => services.AddLogging(b => b.AddProvider(logs)),
            beforeMiddleware: app => app.UseAtyaWebMiddleware());

        await Send(host.GetTestClient(), "once-1");

        logs.ScopeCountsFor("CorrelationId").Should().ContainSingle().Which.Should().Be(1);
    }

    [Theory]
    [InlineData("before")]
    [InlineData("after")]
    [InlineData("twice")]
    public void Registration_Order_Keeps_Feature_Id_First_And_Consumer_Accessor_As_Fallback(string order)
    {
        var services = new ServiceCollection();
        services.AddOptions();
        Action<AtyaProblemDetailsOptions> consumer = o => o.CorrelationIdAccessor = _ => "consumer";

        if (order == "before")
        {
            services.Configure(consumer);
        }

        services.AddAtyaWebMiddleware();
        if (order == "twice")
        {
            services.AddAtyaWebMiddleware();
        }

        if (order is "after" or "twice")
        {
            services.Configure(consumer);
        }

        services.Count(d => d.ServiceType == typeof(IPostConfigureOptions<AtyaProblemDetailsOptions>)).Should().Be(1);

        using var provider = services.BuildServiceProvider();
        var accessor = provider.GetRequiredService<IOptions<AtyaProblemDetailsOptions>>().Value.CorrelationIdAccessor;
        var withFeature = new DefaultHttpContext();
        withFeature.Features.Set(new AtyaCorrelationIdFeature("feature"));

        accessor(withFeature).Should().Be("feature");
        accessor(new DefaultHttpContext()).Should().Be("consumer");
    }

    [Fact]
    public void AddAtyaWebMiddleware_Twice_Still_Applies_Each_Configure_Delegate()
    {
        var services = new ServiceCollection();
        services.AddAtyaWebMiddleware(configureProblemDetails: o => o.IncludeErrorCode = false);
        services.AddAtyaWebMiddleware(configureProblemDetails: o => o.IncludeTraceId = false);

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AtyaProblemDetailsOptions>>().Value;

        options.IncludeErrorCode.Should().BeFalse();
        options.IncludeTraceId.Should().BeFalse();
    }

    // ---- no header literal ----------------------------------------------------------------------------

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

    // ---- helpers --------------------------------------------------------------------------------------

    private static async Task<HttpResponseMessage> Send(HttpClient client, string id)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.TryAddWithoutValidation(Header, id);
        return await client.SendAsync(request, Ct);
    }

    private static async Task<IHost> StartAsync(
        Action<IApplicationBuilder> terminal,
        Action<IServiceCollection>? configureServices = null,
        Action<AtyaWebMiddlewareOptions>? configureMiddleware = null,
        Action<IApplicationBuilder>? beforeMiddleware = null)
    {
        var host = new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.ConfigureServices(services =>
                {
                    configureServices?.Invoke(services);
                    services.AddAtyaWebMiddleware(configureMiddleware);
                });
                web.Configure(app =>
                {
                    beforeMiddleware?.Invoke(app);
                    app.UseAtyaWebMiddleware();
                    terminal(app);
                });
            })
            .Build();

        await host.StartAsync(Ct);
        return host;
    }

    private sealed record Customer(int Id);

    private sealed class ExtendedProblem : AspNetProblemDetails
    {
        public int OrderId { get; set; }
    }

    private sealed class DerivedMapper : IResultToProblemDetailsMapper
    {
        public AspNetProblemDetails Map(Result result, HttpContext httpContext) => Map(result.Error, httpContext);

        public AspNetProblemDetails Map<TValue>(Result<TValue> result, HttpContext httpContext) => Map(result.Error, httpContext);

        public AspNetProblemDetails Map(Error error, HttpContext httpContext)
        {
            var problem = new ExtendedProblem { Status = 422, Title = "Derived", OrderId = 42 };
            problem.Extensions["custom"] = "ext";
            return problem;
        }
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider, ISupportExternalScope
    {
        private IExternalScopeProvider? _scopes;

        public List<Dictionary<string, string?>> Snapshots { get; } = [];

        private List<List<string>> ScopeKeys { get; } = [];

        public List<int> ScopeCountsFor(string key) =>
            [.. ScopeKeys.Select(keys => keys.Count(k => k == key))];

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

        public ILogger CreateLogger(string categoryName) => new Capture(this);

        public void Dispose()
        {
        }

        private sealed class Capture(CapturingLoggerProvider owner) : ILogger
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
                var keys = new List<string>();
                owner._scopes?.ForEachScope(
                    (scope, _) =>
                    {
                        if (scope is IEnumerable<KeyValuePair<string, object?>> pairs)
                        {
                            foreach (var pair in pairs)
                            {
                                snapshot[pair.Key] = pair.Value?.ToString();
                                keys.Add(pair.Key);
                            }
                        }
                    },
                    0);
                owner.Snapshots.Add(snapshot);
                owner.ScopeKeys.Add(keys);
            }
        }
    }
}
