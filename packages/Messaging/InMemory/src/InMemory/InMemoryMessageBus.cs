using Atya.Foundation.Guards;
using Atya.Messaging.Abstractions;

namespace Atya.Messaging.InMemory;

/// <summary>
/// In-memory message publisher and consumer registry.
/// </summary>
/// <typeparam name="TMessage">The message payload type.</typeparam>
public sealed class InMemoryMessageBus<TMessage> :
    IMessagePublisher<TMessage>,
    IMessageConsumerRegistry<TMessage>
{
    /// <summary>
    /// The number of accepted messages retained when no limit is given: 10,000.
    /// </summary>
    public const int DefaultHistoryLimit = 10_000;

    private readonly object _gate = new();
    private readonly List<IMessageConsumer<TMessage>> _consumers = [];
    private readonly Queue<MessageEnvelope<TMessage>> _publishedMessages = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="InMemoryMessageBus{TMessage}"/> class that retains the newest
    /// <see cref="DefaultHistoryLimit"/> accepted messages.
    /// </summary>
    public InMemoryMessageBus()
        : this(DefaultHistoryLimit)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="InMemoryMessageBus{TMessage}"/> class.
    /// </summary>
    /// <param name="historyLimit">
    /// The most accepted messages to retain for <see cref="PublishedMessages"/>. When it is exceeded the oldest
    /// message is dropped. Must be greater than zero.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="historyLimit"/> is zero or negative.</exception>
    public InMemoryMessageBus(int historyLimit)
    {
        HistoryLimit = Guard.AgainstZeroOrNegative(historyLimit);
    }

    /// <summary>
    /// Gets the most accepted messages retained in <see cref="PublishedMessages"/>.
    /// </summary>
    public int HistoryLimit { get; }

    /// <summary>
    /// Gets the newest accepted messages, oldest first, up to <see cref="HistoryLimit"/>.
    /// </summary>
    /// <remarks>
    /// The history is a bounded window, not a log: a long-lived bus never grows past <see cref="HistoryLimit"/>.
    /// </remarks>
    public IReadOnlyList<MessageEnvelope<TMessage>> PublishedMessages
    {
        get
        {
            lock (_gate)
            {
                return _publishedMessages.ToArray();
            }
        }
    }

    /// <summary>
    /// Gets the number of active consumers.
    /// </summary>
    public int ConsumerCount
    {
        get
        {
            lock (_gate)
            {
                return _consumers.Count;
            }
        }
    }

    /// <summary>
    /// Clears the retained history. Subscriptions are not affected.
    /// </summary>
    public void Clear()
    {
        lock (_gate)
        {
            _publishedMessages.Clear();
        }
    }

    /// <inheritdoc />
    public ValueTask<IMessageSubscription> SubscribeAsync(
        IMessageConsumer<TMessage> consumer,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var validatedConsumer = Guard.AgainstNull(consumer);

        lock (_gate)
        {
            _consumers.Add(validatedConsumer);
        }

        return ValueTask.FromResult<IMessageSubscription>(
            new InMemoryMessageSubscription<TMessage>(this, validatedConsumer));
    }

    /// <inheritdoc />
    public async ValueTask PublishAsync(
        TMessage message,
        MessagePublishOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var envelope = MessageEnvelope.Create(message, options);
        IMessageConsumer<TMessage>[] snapshot;

        lock (_gate)
        {
            _publishedMessages.Enqueue(envelope);
            if (_publishedMessages.Count > HistoryLimit)
            {
                _ = _publishedMessages.Dequeue();
            }

            snapshot = _consumers.ToArray();
        }

        foreach (var consumer in snapshot)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await consumer.ConsumeAsync(envelope, cancellationToken).ConfigureAwait(false);
        }
    }

    internal bool Remove(IMessageConsumer<TMessage> consumer)
    {
        lock (_gate)
        {
            return _consumers.Remove(consumer);
        }
    }
}
