using Atya.Foundation.Guards;
using Atya.Messaging.Abstractions;

namespace Atya.Messaging.Outbox;

/// <summary>
/// Publishes messages into the outbox instead of a transport.
/// </summary>
/// <typeparam name="TMessage">The message type. It must be registered in the serializer's contract registry.</typeparam>
public sealed class OutboxPublisher<TMessage> : IMessagePublisher<TMessage>
{
    private readonly IOutboxStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly OutboxMessageSerializer _serializer;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxPublisher{TMessage}"/> class.
    /// </summary>
    /// <param name="store">The outbox store.</param>
    /// <param name="timeProvider">The time provider used to stamp rows.</param>
    /// <param name="serializer">The serializer that maps messages to registered contracts.</param>
    public OutboxPublisher(
        IOutboxStore store,
        TimeProvider timeProvider,
        OutboxMessageSerializer serializer)
    {
        _store = Guard.AgainstNull(store);
        _timeProvider = Guard.AgainstNull(timeProvider);
        _serializer = Guard.AgainstNull(serializer);
    }

    /// <inheritdoc />
    public async ValueTask PublishAsync(
        TMessage message,
        MessagePublishOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var envelope = MessageEnvelope.Create(message, options);
        var outboxMessage = _serializer.Serialize(envelope, _timeProvider.GetUtcNow());
        await _store.AddAsync(outboxMessage, cancellationToken).ConfigureAwait(false);
    }
}
