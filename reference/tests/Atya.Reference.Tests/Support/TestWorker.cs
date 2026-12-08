using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Json;
using Atya.Hosting.BackgroundServices;
using Atya.Messaging.Outbox;
using Atya.Reference.Api;
using Atya.Reference.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Atya.Reference.Tests.Support;

public sealed record RecordedRequest(HttpMethod Method, string Path, IReadOnlyDictionary<string, string> Headers);

/// <summary>Records the worker's outgoing requests and can answer some of them itself (to simulate a failing API).</summary>
public sealed class RecordingHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    private readonly ConcurrentQueue<RecordedRequest> _requests = new();
    private readonly ConcurrentQueue<string> _responseCorrelationIds = new();

    public IReadOnlyList<RecordedRequest> Requests => _requests.ToArray();

    /// <summary>The <c>X-Correlation-ID</c> values the API echoed on its responses.</summary>
    public IReadOnlyList<string> ResponseCorrelationIds => _responseCorrelationIds.ToArray();

    public Func<HttpRequestMessage, HttpResponseMessage?>? Intercept { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _requests.Enqueue(new RecordedRequest(
            request.Method,
            request.RequestUri!.PathAndQuery,
            request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase)));
        if (Intercept?.Invoke(request) is { } answer)
        {
            return answer;
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (response.Headers.TryGetValues("X-Correlation-ID", out var echoed))
        {
            _responseCorrelationIds.Enqueue(string.Join(",", echoed));
        }

        return response;
    }
}

/// <summary>The reference worker as a real <see cref="IHost"/> whose HTTP client talks to the in-process API (real HTTP semantics, no sockets).</summary>
public sealed class TestWorker : IAsyncDisposable
{
    private TestWorker(IHost host, RecordingHandler handler, CapturingLoggerProvider logs, List<Activity> spans, List<Metric> metrics)
    {
        Host = host;
        Handler = handler;
        Logs = logs;
        Spans = spans;
        Metrics = metrics;
    }

    public IHost Host { get; }

    public RecordingHandler Handler { get; }

    public CapturingLoggerProvider Logs { get; }

    public List<Activity> Spans { get; }

    public List<Metric> Metrics { get; }

    public InMemoryOutboxStore Outbox => Host.Services.GetRequiredService<InMemoryOutboxStore>();

    public static async Task<TestWorker> StartAsync(
        TestApi api,
        Action<HostApplicationBuilder>? configure = null,
        TimeProvider? timeProvider = null,
        int maxAttempts = 5,
        bool start = true)
    {
        var logs = new CapturingLoggerProvider();
        var spans = new List<Activity>();
        var metrics = new List<Metric>();
        var handler = new RecordingHandler(api.Server is { } server ? server.CreateHandler() : new SocketsHttpHandler());

        var host = ReferenceWorker.Create(
            [],
            builder =>
            {
                var services = builder.Services;
                _ = builder.Logging.ClearProviders().AddProvider(logs);
                _ = services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => handler));
                _ = services.Configure<WorkerOptions>(options => options.ApiBaseAddress = api.BaseAddress);
                foreach (var name in new[] { PeriodicBackgroundServiceOptionNames.For<OrderPollerService>(), PeriodicBackgroundServiceOptionNames.For<OutboxRelayService>() })
                {
                    _ = services.Configure<PeriodicBackgroundServiceOptions>(name, options =>
                    {
                        options.Interval = TimeSpan.FromMilliseconds(40);
                        options.FailureDelay = TimeSpan.FromMilliseconds(40);
                        options.MaxConsecutiveFailures = null;
                    });
                }

                var relay = new OutboxRelayOptions { MaxAttempts = maxAttempts };
                relay.Backoff.Initial = TimeSpan.FromMilliseconds(10);
                relay.Backoff.Max = TimeSpan.FromMilliseconds(50);
                relay.Backoff.JitterFactor = 0;
                _ = services.AddSingleton(relay);
                if (timeProvider is not null)
                {
                    _ = services.AddSingleton(timeProvider);
                }

                _ = services.AddOpenTelemetry()
                    .WithTracing(tracing => tracing.AddInMemoryExporter(spans))
                    .WithMetrics(meters => meters.AddInMemoryExporter(metrics));
                configure?.Invoke(builder);
            });

        var worker = new TestWorker(host, handler, logs, spans, metrics);
        if (start)
        {
            await host.StartAsync();
        }

        return worker;
    }

    public void Flush()
    {
        _ = Host.Services.GetRequiredService<TracerProvider>().ForceFlush(5000);
        _ = Host.Services.GetRequiredService<MeterProvider>().ForceFlush(5000);
    }

    public async ValueTask DisposeAsync()
    {
        if (Host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStarted.IsCancellationRequested)
        {
            await Host.StopAsync();
        }

        Host.Dispose();
    }

    /// <summary>Places an order through the API, as an outside client would.</summary>
    public static async Task<Guid> PlaceOrderAsync(TestApi api, string key = "seed")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/orders")
        {
            Content = JsonContent.Create(new { customer = "Ada", sku = "SKU-" + key, quantity = 1 }),
        };
        request.Headers.Add(OrderEndpoints.IdempotencyKeyHeader, "seed-" + key + "-" + Guid.NewGuid().ToString("N"));
        using var response = await api.Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var order = await response.Content.ReadFromJsonAsync<Atya.Reference.Api.Orders.OrderDto>();
        return order!.Id;
    }
}
