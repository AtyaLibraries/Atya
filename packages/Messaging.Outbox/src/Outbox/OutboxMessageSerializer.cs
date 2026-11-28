using System.Text.Json;
using Atya.Foundation.Guards;
using Atya.Foundation.Serialization;
using Atya.Messaging.Abstractions;

namespace Atya.Messaging.Outbox;

/// <summary>
/// Serializes message envelopes into outbox rows and back. Rows carry a registered contract name and schema version; the
/// stored data can never choose which CLR type is loaded.
/// </summary>
public sealed class OutboxMessageSerializer
{
    private readonly JsonSerializerOptions _jsonSerializerOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxMessageSerializer"/> class.
    /// </summary>
    /// <param name="registry">The contract registry. It is frozen by this constructor.</param>
    /// <param name="jsonSerializerOptions">Optional serializer options. They are copied.</param>
    public OutboxMessageSerializer(OutboxContractRegistry registry, JsonSerializerOptions? jsonSerializerOptions = null)
    {
        Registry = Guard.AgainstNull(registry);
        Registry.Freeze();
        _jsonSerializerOptions = jsonSerializerOptions is null
            ? JsonSerializerConfiguration.CreateDefault()
            : new JsonSerializerOptions(jsonSerializerOptions);
    }

    /// <summary>
    /// Gets the contract registry.
    /// </summary>
    public OutboxContractRegistry Registry { get; }

    /// <summary>
    /// Creates an outbox row from a message envelope.
    /// </summary>
    /// <typeparam name="TMessage">The message type. It must be registered.</typeparam>
    /// <param name="envelope">The envelope.</param>
    /// <param name="occurredAt">The UTC instant the message is stored.</param>
    /// <returns>The pending row.</returns>
    /// <exception cref="InvalidOperationException"><typeparamref name="TMessage"/> is not registered.</exception>
    public OutboxMessage Serialize<TMessage>(
        MessageEnvelope<TMessage> envelope,
        DateTimeOffset occurredAt)
    {
        Guard.AgainstNull(envelope);

        (string name, int version) = Registry.GetContract(typeof(TMessage));
        var payload = JsonSerializer.Serialize(envelope.Message, _jsonSerializerOptions);

        return new OutboxMessage(
            Guid.NewGuid().ToString("N"),
            name,
            version,
            payload,
            envelope.MessageId,
            envelope.CorrelationId,
            envelope.Headers,
            occurredAt);
    }

    /// <summary>
    /// Deserializes the payload of a row into its registered message type.
    /// </summary>
    /// <param name="message">The row.</param>
    /// <returns>The message and its type.</returns>
    /// <exception cref="OutboxUnknownContractException">The contract name and version are not registered.</exception>
    /// <exception cref="OutboxPayloadException">The payload cannot be deserialized.</exception>
    public (Type MessageType, object Message) Deserialize(OutboxMessage message)
    {
        Guard.AgainstNull(message);

        if (!Registry.TryResolve(message.ContractName, message.SchemaVersion, out Type? messageType))
        {
            throw new OutboxUnknownContractException(message.ContractName, message.SchemaVersion);
        }

        try
        {
            object? value = JsonSerializer.Deserialize(message.Payload, messageType, _jsonSerializerOptions);
            return value is null
                ? throw new OutboxPayloadException(message.Id, "The payload deserialized to null.", innerException: null)
                : (messageType, value);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            throw new OutboxPayloadException(message.Id, "The payload could not be deserialized.", exception);
        }
    }
}

/// <summary>
/// Thrown when a stored contract name and version are not registered. The data will never become valid, so the relay
/// treats this as terminal.
/// </summary>
public sealed class OutboxUnknownContractException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxUnknownContractException"/> class.
    /// </summary>
    /// <param name="contractName">The unknown contract name.</param>
    /// <param name="schemaVersion">The unknown schema version.</param>
    public OutboxUnknownContractException(string contractName, int schemaVersion)
        : base($"Outbox contract '{contractName}' version {schemaVersion} is not registered.")
    {
        ContractName = contractName;
        SchemaVersion = schemaVersion;
    }

    /// <summary>
    /// Gets the unknown contract name.
    /// </summary>
    public string ContractName { get; }

    /// <summary>
    /// Gets the unknown schema version.
    /// </summary>
    public int SchemaVersion { get; }
}

/// <summary>
/// Thrown when a stored payload cannot be deserialized. The relay treats this as terminal.
/// </summary>
public sealed class OutboxPayloadException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxPayloadException"/> class.
    /// </summary>
    /// <param name="messageRowId">The outbox row id.</param>
    /// <param name="reason">A short reason.</param>
    /// <param name="innerException">The underlying exception, if any.</param>
    public OutboxPayloadException(string messageRowId, string reason, Exception? innerException)
        : base($"Outbox message '{messageRowId}': {reason}", innerException)
    {
        MessageRowId = messageRowId;
    }

    /// <summary>
    /// Gets the outbox row id.
    /// </summary>
    public string MessageRowId { get; }
}
