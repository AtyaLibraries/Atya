using Atya.Foundation.Guards;
using Atya.Messaging.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Atya.Messaging.Outbox;

/// <summary>
/// Claims pending outbox messages and delivers them through a transport publisher.
/// </summary>
/// <remarks>
/// Delivery is at least once. If the acknowledgement (<see cref="IOutboxStore.MarkPublishedAsync"/>) fails after a successful
/// publish, no failure is recorded: the claim lease expires and the message is sent again. Consumers should pair the relay
/// with idempotent handling keyed on the message id.
/// </remarks>
public sealed class OutboxRelay
{
    private static readonly Action<ILogger, string, string, bool, Exception?> s_deliveryFailed = LoggerMessage.Define<string, string, bool>(
        LogLevel.Error,
        new EventId(9301, "OutboxDeliveryFailed"),
        "Outbox message {MessageId} failed delivery (handle {Handle}, terminal {Terminal}).");

    private static readonly Action<ILogger, string, string, Exception?> s_ackFailed = LoggerMessage.Define<string, string>(
        LogLevel.Warning,
        new EventId(9302, "OutboxAcknowledgeFailed"),
        "Outbox message {MessageId} was published but acknowledging it failed (handle {Handle}); it will be sent again when the lease lapses.");

    private static readonly Action<ILogger, string, Exception?> s_claimLost = LoggerMessage.Define<string>(
        LogLevel.Warning,
        new EventId(9303, "OutboxClaimLost"),
        "Outbox claim {Token} was lost; the rest of the batch is left for the next claim.");

    private readonly IOutboxStore _store;
    private readonly IMessagePublisher _publisher;
    private readonly TimeProvider _timeProvider;
    private readonly OutboxRelayOptions _options;
    private readonly OutboxMessageSerializer _serializer;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxRelay"/> class.
    /// </summary>
    /// <param name="store">The outbox store.</param>
    /// <param name="publisher">The transport publisher.</param>
    /// <param name="timeProvider">The time provider.</param>
    /// <param name="registry">The contract registry. It is frozen by this constructor.</param>
    /// <param name="options">The relay options.</param>
    /// <param name="logger">An optional logger for failures.</param>
    /// <param name="serializer">An optional serializer; defaults to one over <paramref name="registry"/>.</param>
    public OutboxRelay(
        IOutboxStore store,
        IMessagePublisher publisher,
        TimeProvider timeProvider,
        OutboxContractRegistry registry,
        OutboxRelayOptions options,
        ILogger<OutboxRelay>? logger = null,
        OutboxMessageSerializer? serializer = null)
    {
        _store = Guard.AgainstNull(store);
        _publisher = Guard.AgainstNull(publisher);
        _timeProvider = Guard.AgainstNull(timeProvider);
        Guard.AgainstNull(registry);
        _options = Guard.AgainstNull(options);
        Validate(_options);
        _serializer = serializer ?? new OutboxMessageSerializer(registry);
        _logger = logger ?? NullLogger<OutboxRelay>.Instance;
    }

    /// <summary>
    /// Claims and delivers up to <see cref="OutboxRelayOptions.BatchSize"/> messages.
    /// </summary>
    /// <param name="cancellationToken">A token that can cancel the pass. Unprocessed claimed messages become claimable when the lease lapses.</param>
    /// <returns>The result of the pass.</returns>
    public ValueTask<OutboxRelayResult> PublishPendingAsync(CancellationToken cancellationToken = default) =>
        PublishPendingAsync(_options.BatchSize, cancellationToken);

    /// <summary>
    /// Claims and delivers up to <paramref name="maxCount"/> messages.
    /// </summary>
    /// <param name="maxCount">The maximum number of messages to claim.</param>
    /// <param name="cancellationToken">A token that can cancel the pass.</param>
    /// <returns>The result of the pass.</returns>
    public async ValueTask<OutboxRelayResult> PublishPendingAsync(
        int maxCount,
        CancellationToken cancellationToken = default)
    {
        Guard.AgainstZeroOrNegative(maxCount);
        cancellationToken.ThrowIfCancellationRequested();

        OutboxClaim claim = await _store
            .ClaimAsync(maxCount, _options.ClaimLease, _options.Owner, cancellationToken)
            .ConfigureAwait(false);

        DateTimeOffset leaseExpiresAt = claim.LeaseExpiresAtUtc;
        int published = 0;
        int failed = 0;
        int terminal = 0;
        int processed = 0;

        foreach (OutboxMessage message in claim.Messages)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Never publish from a lapsed claim: renew when under half the lease remains, and stop if it was lost.
            DateTimeOffset now = _timeProvider.GetUtcNow();
            if (leaseExpiresAt - now < _options.ClaimLease / 2)
            {
                OutboxTransition renewal = await _store.RenewAsync(claim.Token, _options.ClaimLease, cancellationToken).ConfigureAwait(false);
                if (renewal != OutboxTransition.Applied)
                {
                    s_claimLost(_logger, claim.Token.Value, null);
                    break;
                }

                leaseExpiresAt = _timeProvider.GetUtcNow() + _options.ClaimLease;
            }

            processed++;
            (bool delivered, Exception? failure) = await DeliverAsync(message, cancellationToken).ConfigureAwait(false);
            if (delivered)
            {
                published++;
                OutboxTransition ack = await AcknowledgeAsync(claim.Token, message, cancellationToken).ConfigureAwait(false);
                if (ack == OutboxTransition.ClaimLost)
                {
                    s_claimLost(_logger, claim.Token.Value, null);
                    break;
                }

                continue;
            }

            failed++;
            (bool isTerminal, bool lost) = await RecordFailureAsync(claim.Token, message, failure!, cancellationToken).ConfigureAwait(false);
            if (isTerminal)
            {
                terminal++;
            }

            if (lost)
            {
                s_claimLost(_logger, claim.Token.Value, null);
                break;
            }
        }

        return new OutboxRelayResult(
            claim.Messages.Count,
            published,
            failed,
            terminal,
            claim.Messages.Count - processed);
    }

    private static void Validate(OutboxRelayOptions options)
    {
        Guard.AgainstZeroOrNegative(options.MaxAttempts);
        Guard.AgainstZeroOrNegative(options.BatchSize);
        Guard.AgainstZeroOrNegative(options.MaxFailureLength);
        Guard.AgainstNullOrWhiteSpace(options.Owner);
        if (options.ClaimLease <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "ClaimLease must be greater than zero.");
        }

        OutboxBackoffOptions backoff = options.Backoff;
        if (backoff.Initial <= TimeSpan.Zero || backoff.Max < backoff.Initial || backoff.Factor < 1 || backoff.JitterFactor is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Backoff needs Initial > 0, Max >= Initial, Factor >= 1 and JitterFactor in [0, 1].");
        }
    }

    private async ValueTask<(bool Delivered, Exception? Failure)> DeliverAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            (Type messageType, object payload) = _serializer.Deserialize(message);
            var publishOptions = new MessagePublishOptions(message.MessageId, message.CorrelationId, message.Headers);
            await _publisher.PublishAsync(messageType, payload, publishOptions, cancellationToken).ConfigureAwait(false);
            return (true, null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return (false, exception);
        }
    }

    private async ValueTask<OutboxTransition> AcknowledgeAsync(OutboxClaimToken token, OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            return await _store.MarkPublishedAsync(token, message.Id, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Publish succeeded. Do not record a failure: the lease will lapse and the row is re-sent (at-least-once).
            s_ackFailed(_logger, message.MessageId, Guid.NewGuid().ToString("N"), exception);
            return OutboxTransition.Applied;
        }
    }

    private async ValueTask<(bool Terminal, bool ClaimLost)> RecordFailureAsync(
        OutboxClaimToken token,
        OutboxMessage message,
        Exception exception,
        CancellationToken cancellationToken)
    {
        int attempt = message.AttemptCount + 1;
        bool terminal = exception is OutboxUnknownContractException or OutboxPayloadException
            || attempt >= _options.MaxAttempts;
        DateTimeOffset? nextAttemptAt = terminal ? null : _timeProvider.GetUtcNow() + ComputeDelay(attempt);
        string handle = Guid.NewGuid().ToString("N");
        OutboxFailure failure = Describe(exception, handle);

        s_deliveryFailed(_logger, message.MessageId, handle, terminal, exception);

        OutboxTransition transition = await _store
            .MarkFailedAsync(token, message.Id, failure, nextAttemptAt, terminal, cancellationToken)
            .ConfigureAwait(false);

        return (terminal, transition == OutboxTransition.ClaimLost);
    }

    private OutboxFailure Describe(Exception exception, string handle)
    {
        OutboxFailure described;
        try
        {
            described = _options.DescribeFailure?.Invoke(exception) ?? Default(exception);
        }
        catch (Exception)
        {
            described = Default(exception);
        }

        string errorType = OutboxFailureRedactor.Sanitize(described.ErrorType, 256);
        return new OutboxFailure(
            string.IsNullOrEmpty(errorType) ? "Exception" : errorType,
            OutboxFailureRedactor.Sanitize(described.Description, _options.MaxFailureLength),
            handle);

        static OutboxFailure Default(Exception exception) =>
            new(exception.GetType().FullName ?? exception.GetType().Name, exception.GetType().Name, null);
    }

    private TimeSpan ComputeDelay(int attempt)
    {
        OutboxBackoffOptions backoff = _options.Backoff;
        double seconds = backoff.Initial.TotalSeconds * Math.Pow(backoff.Factor, attempt - 1);
        double capped = Math.Min(backoff.Max.TotalSeconds, double.IsFinite(seconds) ? seconds : backoff.Max.TotalSeconds);

        if (backoff.JitterFactor > 0)
        {
            double spread = (Random.Shared.NextDouble() * 2) - 1;
            capped = Math.Min(backoff.Max.TotalSeconds, Math.Max(0, capped * (1 + (backoff.JitterFactor * spread))));
        }

        return TimeSpan.FromSeconds(capped);
    }
}
