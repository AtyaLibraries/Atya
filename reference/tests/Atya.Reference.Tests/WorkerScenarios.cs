using System.Diagnostics;
using System.Net;
using Atya.Application.Idempotency;
using Atya.Foundation.Results;
using Atya.Hosting.BackgroundServices;
using Atya.Messaging.Abstractions;
using Atya.Messaging.InMemory;
using Atya.Messaging.Outbox;
using Atya.Reference.Api.Orders;
using Atya.Reference.Tests.Support;
using Atya.Reference.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atya.Reference.Tests;

/// <summary>Scenarios W1-W5 and A9: the worker and the API composed end to end through the real packages.</summary>
public sealed class WorkerScenarios
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task W1_A_Placed_Order_Is_Polled_Relayed_Handled_And_Fulfilled_Exactly_Once()
    {
        await using var api = await TestApi.StartAsync();
        var id = await TestWorker.PlaceOrderAsync(api);
        await using var worker = await TestWorker.StartAsync(api);

        await Polling.UntilAsync(() => api.Orders.Find(id)?.Status == OrderStatus.Fulfilled, "the order is fulfilled");
        await Polling.UntilAsync(() => worker.Outbox.Messages.Any(m => m.Status == OutboxMessageStatus.Published), "the outbox row is published");

        api.Orders.FulfilledCount.Should().Be(1);
        var rows = worker.Outbox.Messages.Where(m => m.ContractName == ReferenceWorker.AcceptedContract).ToList();
        rows.Should().ContainSingle().Which.Status.Should().Be(OutboxMessageStatus.Published);
        rows[0].MessageId.Should().Be($"order-accepted-{id:N}");
        worker.Handler.Requests.Count(r => r.Method == HttpMethod.Post && r.Path.EndsWith("/fulfil", StringComparison.Ordinal)).Should().Be(1);
    }

    [Fact]
    public async Task W2_A_Duplicate_Delivery_Has_One_Side_Effect_Through_Idempotency_On_Both_Sides()
    {
        await using var api = await TestApi.StartAsync();
        var id = await TestWorker.PlaceOrderAsync(api);
        await using var worker = await TestWorker.StartAsync(api, builder =>
            builder.Services.AddSingleton<IMessagePublisher>(sp => new DuplicatingTransport(sp.GetRequiredService<InMemoryMessageBus<OrderAccepted>>())));

        await Polling.UntilAsync(() => api.Orders.Find(id)?.Status == OrderStatus.Fulfilled, "the order is fulfilled");
        await Polling.UntilAsync(() => worker.Outbox.Messages.Any(m => m.Status == OutboxMessageStatus.Published), "the outbox row is published");

        var bus = worker.Host.Services.GetRequiredService<InMemoryMessageBus<OrderAccepted>>();
        bus.PublishedMessages.Should().HaveCount(2, "the transport delivered the envelope twice");
        api.Orders.FulfilledCount.Should().Be(1);
        worker.Handler.Requests.Count(r => r.Path.EndsWith("/fulfil", StringComparison.Ordinal)).Should().Be(1, "the worker deduplicates on the message id");

        // API side: the same fulfil key replays instead of running again.
        using var replay = new HttpRequestMessage(HttpMethod.Post, $"/orders/{id}/fulfil");
        replay.Headers.Add("Idempotency-Key", $"order-accepted-{id:N}");
        using var response = await api.Client.SendAsync(replay, Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        api.Orders.FulfilledCount.Should().Be(1);
    }

    [Fact]
    public async Task W3_A_Poison_Message_Backs_Off_Then_Fails_Terminally_While_The_Worker_Stays_Healthy()
    {
        await using var api = await TestApi.StartAsync();
        var id = await TestWorker.PlaceOrderAsync(api);
        var failing = new FailingConsumer();
        await using var worker = await TestWorker.StartAsync(
            api,
            builder => builder.Services.AddSingleton<IMessageConsumer<OrderAccepted>>(failing),
            maxAttempts: 3);

        await Polling.UntilAsync(() => worker.Outbox.Messages.Any(m => m.Status == OutboxMessageStatus.Failed), "the row is terminally failed");

        var row = worker.Outbox.Messages.Single();
        row.Status.Should().Be(OutboxMessageStatus.Failed);
        row.AttemptCount.Should().Be(3);
        failing.Calls.Should().Be(3);
        row.LastFailure.Should().NotBeNull();
        api.Orders.Find(id)!.Status.Should().Be(OrderStatus.Placed);
        var health = await worker.Host.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync(Ct);
        health.Status.Should().Be(HealthStatus.Healthy);

        // The worker keeps running: a later order is still polled and enqueued.
        _ = await TestWorker.PlaceOrderAsync(api, "second");
        await Polling.UntilAsync(() => worker.Outbox.Messages.Count == 2, "the next order is enqueued");
    }

    [Fact]
    public async Task W4_Invalid_Worker_Options_Fail_Host_Start_And_Stop_Cancels_Both_Periodic_Services()
    {
        await using var api = await TestApi.StartAsync();
        await using (var invalid = await TestWorker.StartAsync(
                         api,
                         builder => builder.Services.Configure<PeriodicBackgroundServiceOptions>(
                             PeriodicBackgroundServiceOptionNames.For<OrderPollerService>(),
                             options => options.Interval = TimeSpan.Zero),
                         start: false))
        {
            var start = async () => await invalid.Host.StartAsync(Ct);

            var failure = (await start.Should().ThrowAsync<OptionsValidationException>()).Which;
            failure.Message.Should().Contain("Interval").And.Contain(nameof(OrderPollerService));
        }

        var unobserved = new List<Exception>();
        void Observe(object? sender, UnobservedTaskExceptionEventArgs args) => unobserved.Add(args.Exception);
        TaskScheduler.UnobservedTaskException += Observe;
        try
        {
            await using var worker = await TestWorker.StartAsync(api);
            await Polling.UntilAsync(() => worker.Handler.Requests.Count > 0, "the poller ticked at least once");

            var stopwatch = Stopwatch.StartNew();
            using var stopTimeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            stopTimeout.CancelAfter(TimeSpan.FromSeconds(5));
            await worker.Host.StopAsync(stopTimeout.Token);
            stopwatch.Stop();

            stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
            var requestsAtStop = worker.Handler.Requests.Count;
            await Task.Delay(300, Ct);
            worker.Handler.Requests.Count.Should().Be(requestsAtStop, "no periodic service ticks after StopAsync");
            GC.Collect();
            GC.WaitForPendingFinalizers();
            unobserved.Should().BeEmpty();
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= Observe;
        }
    }

    [Fact]
    public async Task W5_A_Failing_API_Gives_The_Matching_Error_Kind_And_The_Worker_Retries_Without_Crashing()
    {
        await using var api = await TestApi.StartAsync();
        var id = await TestWorker.PlaceOrderAsync(api);
        var failures = 0;
        await using var worker = await TestWorker.StartAsync(api, start: false);
        worker.Handler.Intercept = request =>
        {
            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath.EndsWith("/fulfil", StringComparison.Ordinal) && Interlocked.Increment(ref failures) <= 2)
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            }

            return null;
        };

        var client = worker.Host.Services.GetRequiredService<OrdersApiClient>();
        var direct = await client.FulfilAsync(id, "probe-key", Ct);
        direct.IsFailure.Should().BeTrue();
        direct.Error.Kind.Should().Be(ErrorKind.Unavailable);

        await worker.Host.StartAsync(Ct);
        await Polling.UntilAsync(() => api.Orders.Find(id)?.Status == OrderStatus.Fulfilled, "the order is fulfilled after the API recovers");
        await Polling.UntilAsync(() => worker.Outbox.Messages.Any(m => m.Status == OutboxMessageStatus.Published), "the row is published");

        worker.Outbox.Messages.Single().AttemptCount.Should().BeGreaterThan(1, "the first attempt failed and the relay retried");
        var health = await worker.Host.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync(Ct);
        health.Status.Should().Be(HealthStatus.Healthy);
        api.Orders.FulfilledCount.Should().Be(1);
    }

    [Fact]
    public async Task A8_The_Correlation_Id_Reaches_The_API_Through_The_Workers_Http_Client()
    {
        await using var api = await TestApi.StartAsync();
        _ = await TestWorker.PlaceOrderAsync(api);
        await using var worker = await TestWorker.StartAsync(api);

        await Polling.UntilAsync(() => worker.Handler.Requests.Any(r => r.Path.StartsWith("/orders?", StringComparison.Ordinal)), "the poller called the API");

        var outgoing = worker.Handler.Requests.First(r => r.Path.StartsWith("/orders?", StringComparison.Ordinal));
        outgoing.Headers.Should().ContainKey("X-Correlation-ID");
        var id = outgoing.Headers["X-Correlation-ID"];
        id.Should().MatchRegex("^[A-Za-z0-9._:-]{1,128}$");
        // The API accepted the id (it is valid) and echoed the same value on its response.
        await Polling.UntilAsync(() => worker.Handler.ResponseCorrelationIds.Contains(id), "the API echoed the worker's correlation id");
    }

    [Fact]
    public async Task A9_Telemetry_Uses_Route_Templates_Links_Worker_To_API_And_Keeps_Metric_Tags_Bounded()
    {
        // Real loopback HTTP: the client span comes from HttpClient's own diagnostics, which an in-process handler bypasses.
        await using var api = await TestApi.StartAsync(kestrel: true);
        var id = await TestWorker.PlaceOrderAsync(api);
        await using var worker = await TestWorker.StartAsync(api);
        await Polling.UntilAsync(() => api.Orders.Find(id)?.Status == OrderStatus.Fulfilled, "the order is fulfilled");
        using var get = await api.Client.GetAsync($"/orders/{id}", Ct);
        worker.Flush();
        api.Flush();

        // Server spans are named and tagged by route template, never by the raw path.
        var serverSpans = api.Spans.Where(s => s.Kind == ActivityKind.Server).ToList();
        serverSpans.Should().NotBeEmpty();
        serverSpans.Should().NotContain(s => s.DisplayName.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase));
        serverSpans.Select(s => s.GetTagItem("http.route")?.ToString()).Should().Contain("/orders/{id:guid}");

        // The worker's client span comes from the Http.Client's HttpClient and is the parent of the API's server span.
        var dump = string.Join(" | ", worker.Spans.Select(x => $"{x.Source.Name}:{x.Kind}:{x.DisplayName}:{string.Join(",", x.Tags.Select(t => t.Key))}"));
        var clientSpan = worker.Spans.FirstOrDefault(s => s.Kind == ActivityKind.Client && s.GetTagItem("url.full")?.ToString()?.Contains("/orders", StringComparison.Ordinal) == true);
        clientSpan.Should().NotBeNull(dump);
        var linked = serverSpans.Where(s => s.TraceId == clientSpan!.TraceId && s.ParentSpanId == clientSpan!.SpanId).ToList();
        linked.Should().NotBeEmpty("parent/child linkage holds across worker -> API");

        // Atya metrics are emitted with bounded tags only.
        var created = api.Metrics.Last(m => m.Name == "orders.created");
        var tags = new List<KeyValuePair<string, object?>>();
        foreach (var point in created.GetMetricPoints())
        {
            foreach (var tag in point.Tags)
            {
                tags.Add(tag);
            }
        }

        tags.Should().NotBeEmpty();
        tags.Select(t => t.Key).Should().OnlyContain(k => k == "operation" || k == "outcome");
        tags.Select(t => t.Value?.ToString()).Should().NotContain(v => v != null && v.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase));
    }

    private sealed class DuplicatingTransport(InMemoryMessageBus<OrderAccepted> bus) : IMessagePublisher
    {
        public async ValueTask PublishAsync(Type messageType, object message, MessagePublishOptions? options = null, CancellationToken cancellationToken = default)
        {
            await bus.PublishAsync((OrderAccepted)message, options, cancellationToken);
            await bus.PublishAsync((OrderAccepted)message, options, cancellationToken);
        }
    }

    private sealed class FailingConsumer : IMessageConsumer<OrderAccepted>
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public ValueTask ConsumeAsync(MessageEnvelope<OrderAccepted> envelope, CancellationToken cancellationToken = default)
        {
            _ = Interlocked.Increment(ref _calls);
            throw new InvalidOperationException("handler always fails");
        }
    }
}
