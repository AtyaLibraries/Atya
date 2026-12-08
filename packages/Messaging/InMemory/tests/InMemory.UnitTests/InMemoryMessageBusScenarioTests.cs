using System.Collections.Concurrent;
using Atya.Messaging.Abstractions;

namespace Atya.Messaging.InMemory.UnitTests;

/// <summary>
/// ATYA-061 scenarios for the in-memory bus: interleaved publish/subscribe/unsubscribe, consumer failure and
/// cancellation paths. Every test asserts an invariant of the documented delivery contract.
/// </summary>
public sealed class InMemoryMessageBusScenarioTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Parallel_Publishers_Deliver_Every_Message_To_Every_Consumer_Exactly_Once()
    {
        var bus = new InMemoryMessageBus<int>();
        var seen = new ConcurrentDictionary<string, ConcurrentBag<string>>();
        for (int consumer = 0; consumer < 3; consumer++)
        {
            string name = "c" + consumer;
            seen[name] = [];
            await bus.SubscribeAsync(
                new DelegateMessageConsumer<int>((envelope, _) =>
                {
                    seen[name].Add(envelope.MessageId);
                    return ValueTask.CompletedTask;
                }),
                Ct);
        }

        using var barrier = new Barrier(8);
        Task[] publishers = Enumerable.Range(0, 8).Select(worker => Task.Run(async () =>
        {
            barrier.SignalAndWait();
            for (int i = 0; i < 200; i++)
            {
                await bus.PublishAsync((worker * 1000) + i, cancellationToken: Ct);
            }
        }, Ct)).ToArray();
        await Task.WhenAll(publishers);

        bus.PublishedMessages.Should().HaveCount(1600);
        bus.PublishedMessages.Select(m => m.MessageId).Should().OnlyHaveUniqueItems();
        foreach (ConcurrentBag<string> received in seen.Values)
        {
            received.Should().HaveCount(1600).And.OnlyHaveUniqueItems();
        }
    }

    [Fact]
    public async Task Subscribe_And_Unsubscribe_Interleaved_With_Publishing_Never_Corrupts_The_Consumer_Set()
    {
        var bus = new InMemoryMessageBus<int>();
        int stableDeliveries = 0;
        await bus.SubscribeAsync(
            new DelegateMessageConsumer<int>((_, _) =>
            {
                Interlocked.Increment(ref stableDeliveries);
                return ValueTask.CompletedTask;
            }),
            Ct);
        using var stop = new CancellationTokenSource();
        int published = 0;

        Task publisher = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                await bus.PublishAsync(1, cancellationToken: Ct);
                Interlocked.Increment(ref published);
            }
        }, Ct);
        Task[] churners = Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            for (int i = 0; i < 500; i++)
            {
                IMessageSubscription subscription = await bus.SubscribeAsync(
                    new DelegateMessageConsumer<int>((_, _) => ValueTask.CompletedTask),
                    Ct);
                await subscription.UnsubscribeAsync(Ct);
                await subscription.UnsubscribeAsync(Ct);
            }
        }, Ct)).ToArray();

        await Task.WhenAll(churners);
        await stop.CancelAsync();
        await publisher;

        bus.ConsumerCount.Should().Be(1, "every churned consumer unsubscribed, and a second unsubscribe is a no-op");
        stableDeliveries.Should().Be(published, "the stable consumer sees every message exactly once");
        bus.PublishedMessages.Should().HaveCount(published);
    }

    [Fact]
    public async Task A_Throwing_Consumer_Fails_The_Publish_After_The_Message_Is_Stored_And_Skips_Later_Consumers()
    {
        var bus = new InMemoryMessageBus<string>();
        var later = new List<string>();
        await bus.SubscribeAsync(new DelegateMessageConsumer<string>((_, _) => throw new InvalidOperationException("consumer down")), Ct);
        await bus.SubscribeAsync(new DelegateMessageConsumer<string>((e, _) => { later.Add(e.Message); return ValueTask.CompletedTask; }), Ct);

        Func<Task> publish = async () => await bus.PublishAsync("m1", cancellationToken: Ct);

        await publish.Should().ThrowAsync<InvalidOperationException>().WithMessage("consumer down");
        bus.PublishedMessages.Should().ContainSingle().Which.Message.Should().Be("m1");
        later.Should().BeEmpty("delivery stops at the first failing consumer");
    }

    [Fact]
    public async Task Cancelling_Between_Consumers_Stops_The_Fan_Out_But_Keeps_The_Stored_Message()
    {
        var bus = new InMemoryMessageBus<string>();
        using var source = new CancellationTokenSource();
        var delivered = new List<string>();
        await bus.SubscribeAsync(new DelegateMessageConsumer<string>((_, _) => { delivered.Add("first"); source.Cancel(); return ValueTask.CompletedTask; }), Ct);
        await bus.SubscribeAsync(new DelegateMessageConsumer<string>((_, _) => { delivered.Add("second"); return ValueTask.CompletedTask; }), Ct);

        Func<Task> publish = async () => await bus.PublishAsync("m1", cancellationToken: source.Token);

        await publish.Should().ThrowAsync<OperationCanceledException>();
        delivered.Should().Equal("first");
        bus.PublishedMessages.Should().ContainSingle();
    }

    [Fact]
    public async Task A_Consumer_Unsubscribing_During_Delivery_Does_Not_Skip_Or_Repeat_Other_Consumers_For_That_Message()
    {
        var bus = new InMemoryMessageBus<string>();
        var calls = new List<string>();
        IMessageSubscription? first = null;
        first = await bus.SubscribeAsync(
            new DelegateMessageConsumer<string>(async (_, token) =>
            {
                calls.Add("first");
                await first!.UnsubscribeAsync(token);
            }),
            Ct);
        await bus.SubscribeAsync(new DelegateMessageConsumer<string>((_, _) => { calls.Add("second"); return ValueTask.CompletedTask; }), Ct);

        await bus.PublishAsync("m1", cancellationToken: Ct);
        await bus.PublishAsync("m2", cancellationToken: Ct);

        calls.Should().Equal("first", "second", "second");
        bus.ConsumerCount.Should().Be(1);
    }
}
