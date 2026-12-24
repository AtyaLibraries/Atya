using Atya.Messaging.Abstractions;

namespace Atya.Messaging.InMemory.UnitTests;

/// <summary>
/// ATYA-060: the documented semantics of the in-memory bus, including the bounded history.
/// </summary>
public sealed class InMemoryMessageBusSemanticsTests
{
    [Fact]
    public async Task History_Keeps_Only_The_Newest_Messages_In_Order()
    {
        var bus = new InMemoryMessageBus<int>(historyLimit: 3);

        for (var i = 1; i <= 5; i++)
        {
            await bus.PublishAsync(i, cancellationToken: TestContext.Current.CancellationToken);
        }

        bus.PublishedMessages.Select(e => e.Message).Should().Equal(3, 4, 5);
        bus.HistoryLimit.Should().Be(3);
    }

    [Fact]
    public async Task The_Default_Limit_Is_Ten_Thousand_Newest_Messages()
    {
        var bus = new InMemoryMessageBus<int>();

        for (var i = 0; i < InMemoryMessageBus<int>.DefaultHistoryLimit + 5; i++)
        {
            await bus.PublishAsync(i, cancellationToken: TestContext.Current.CancellationToken);
        }

        bus.HistoryLimit.Should().Be(10_000);
        bus.PublishedMessages.Should().HaveCount(10_000);
        bus.PublishedMessages[0].Message.Should().Be(5);
        bus.PublishedMessages[^1].Message.Should().Be(10_004);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_Non_Positive_Limit_Is_Rejected(int limit)
    {
        var act = () => new InMemoryMessageBus<string>(limit);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Clear_Drops_The_History_But_Keeps_Subscriptions()
    {
        var bus = new InMemoryMessageBus<string>();
        var delivered = 0;
        await bus.SubscribeAsync(
            new DelegateMessageConsumer<string>((_, _) =>
            {
                delivered++;
                return ValueTask.CompletedTask;
            }),
            TestContext.Current.CancellationToken);
        await bus.PublishAsync("one", cancellationToken: TestContext.Current.CancellationToken);

        bus.Clear();
        await bus.PublishAsync("two", cancellationToken: TestContext.Current.CancellationToken);

        bus.PublishedMessages.Select(e => e.Message).Should().Equal("two");
        bus.ConsumerCount.Should().Be(1);
        delivered.Should().Be(2);
    }

    [Fact]
    public async Task A_Throwing_Consumer_Propagates_Skips_Later_Consumers_And_Keeps_The_Accepted_Message()
    {
        var bus = new InMemoryMessageBus<string>();
        var laterRan = false;
        await bus.SubscribeAsync(
            new DelegateMessageConsumer<string>((_, _) => throw new InvalidOperationException("boom")),
            TestContext.Current.CancellationToken);
        await bus.SubscribeAsync(
            new DelegateMessageConsumer<string>((_, _) =>
            {
                laterRan = true;
                return ValueTask.CompletedTask;
            }),
            TestContext.Current.CancellationToken);

        var act = async () => await bus.PublishAsync("one", cancellationToken: TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<InvalidOperationException>();
        laterRan.Should().BeFalse();
        bus.PublishedMessages.Should().ContainSingle();
    }

    [Fact]
    public async Task A_Message_Published_With_A_Cancelled_Token_Is_Not_Accepted()
    {
        var bus = new InMemoryMessageBus<string>();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        var act = async () => await bus.PublishAsync("one", cancellationToken: source.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        bus.PublishedMessages.Should().BeEmpty();
    }

    [Fact]
    public async Task Subscriptions_Added_During_Delivery_Only_Affect_The_Next_Publish()
    {
        var bus = new InMemoryMessageBus<string>();
        var lateSaw = new List<string>();
        var subscribed = false;
        await bus.SubscribeAsync(
            new DelegateMessageConsumer<string>(async (first, token) =>
            {
                if (!subscribed)
                {
                    subscribed = true;
                    _ = await bus.SubscribeAsync(
                        new DelegateMessageConsumer<string>((e, _) =>
                        {
                            lateSaw.Add(e.Message);
                            return ValueTask.CompletedTask;
                        }),
                        token);
                }
            }),
            TestContext.Current.CancellationToken);

        await bus.PublishAsync("first", cancellationToken: TestContext.Current.CancellationToken);
        await bus.PublishAsync("second", cancellationToken: TestContext.Current.CancellationToken);

        lateSaw.Should().Equal("second");
    }

    [Fact]
    public async Task A_Consumer_Can_Publish_To_The_Same_Bus_Without_Deadlock()
    {
        var bus = new InMemoryMessageBus<string>();
        var order = new List<string>();
        await bus.SubscribeAsync(
            new DelegateMessageConsumer<string>(async (e, token) =>
            {
                order.Add($"start {e.Message}");
                if (e.Message == "outer")
                {
                    await bus.PublishAsync("inner", cancellationToken: token);
                }

                order.Add($"end {e.Message}");
            }),
            TestContext.Current.CancellationToken);

        await bus.PublishAsync("outer", cancellationToken: TestContext.Current.CancellationToken).AsTask()
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        order.Should().Equal("start outer", "start inner", "end inner", "end outer");
        bus.PublishedMessages.Select(e => e.Message).Should().Equal("outer", "inner");
    }

    [Fact]
    public async Task Concurrent_Publishers_Never_Exceed_The_Limit_Or_Lose_The_Window()
    {
        var bus = new InMemoryMessageBus<int>(historyLimit: 100);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(worker => Task.Run(
            async () =>
            {
                for (var i = 0; i < 1_000; i++)
                {
                    await bus.PublishAsync((worker * 1_000) + i, cancellationToken: TestContext.Current.CancellationToken);
                }
            },
            TestContext.Current.CancellationToken)));

        bus.PublishedMessages.Should().HaveCount(100);
    }
}
