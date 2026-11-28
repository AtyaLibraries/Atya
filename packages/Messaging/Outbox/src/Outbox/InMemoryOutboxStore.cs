using Atya.Foundation.Guards;

namespace Atya.Messaging.Outbox;

/// <summary>
/// A thread-safe, single-process outbox store for tests, samples and contract exercises. It is not durable and does not
/// participate in any transaction, so it is not a production outbox.
/// </summary>
public sealed class InMemoryOutboxStore : IOutboxStore
{
    private readonly object _sync = new();
    private readonly List<OutboxMessage> _messages = [];
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="InMemoryOutboxStore"/> class.
    /// </summary>
    /// <param name="timeProvider">The time provider that defines now.</param>
    public InMemoryOutboxStore(TimeProvider timeProvider)
    {
        _timeProvider = Guard.AgainstNull(timeProvider);
    }

    /// <inheritdoc />
    public bool IsEphemeral => true;

    /// <summary>
    /// Gets a snapshot of every stored message.
    /// </summary>
    public IReadOnlyList<OutboxMessage> Messages
    {
        get
        {
            lock (_sync)
            {
                return _messages.ToArray();
            }
        }
    }

    /// <inheritdoc />
    public ValueTask AddAsync(
        OutboxMessage message,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstNull(message);

        lock (_sync)
        {
            if (_messages.Any(candidate => string.Equals(candidate.Id, message.Id, StringComparison.Ordinal)))
            {
                throw new ArgumentException($"Outbox message '{message.Id}' already exists.", nameof(message));
            }

            _messages.Add(message);
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask<OutboxClaim> ClaimAsync(
        int maxCount,
        TimeSpan lease,
        string owner,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstZeroOrNegative(maxCount);
        Guard.AgainstNullOrWhiteSpace(owner);
        ValidatePositive(lease, nameof(lease));

        lock (_sync)
        {
            DateTimeOffset now = _timeProvider.GetUtcNow();
            DateTimeOffset expiresAt = now + lease;
            var token = new OutboxClaimToken(Guid.NewGuid().ToString("N"));

            // One atomic selection and stamp. Expired claims are reclaimed here, so a crashed relay needs no recovery job.
            string[] ids = _messages
                .Where(message => IsEligible(message, now))
                .OrderBy(message => message.NextAttemptAt)
                .ThenBy(message => message.OccurredAt)
                .ThenBy(message => message.Id, StringComparer.Ordinal)
                .Take(maxCount)
                .Select(message => message.Id)
                .ToArray();

            var claimed = new List<OutboxMessage>(ids.Length);
            foreach (string id in ids)
            {
                int index = IndexOf(id);
                OutboxMessage stamped = _messages[index].Claim(token, owner, expiresAt);
                _messages[index] = stamped;
                claimed.Add(stamped);
            }

            return ValueTask.FromResult(new OutboxClaim(token, expiresAt, claimed));
        }
    }

    /// <inheritdoc />
    public ValueTask<OutboxTransition> RenewAsync(
        OutboxClaimToken token,
        TimeSpan extension,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstNull(token);
        ValidatePositive(extension, nameof(extension));

        lock (_sync)
        {
            DateTimeOffset expiresAt = _timeProvider.GetUtcNow() + extension;
            bool renewed = false;
            for (int index = 0; index < _messages.Count; index++)
            {
                OutboxMessage message = _messages[index];
                if (message.Status == OutboxMessageStatus.Claimed && message.ClaimToken == token)
                {
                    _messages[index] = message.Renew(expiresAt);
                    renewed = true;
                }
            }

            return ValueTask.FromResult(renewed ? OutboxTransition.Applied : OutboxTransition.ClaimLost);
        }
    }

    /// <inheritdoc />
    public ValueTask<OutboxTransition> MarkPublishedAsync(
        OutboxClaimToken token,
        string id,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstNull(token);
        Guard.AgainstNullOrWhiteSpace(id);

        return ValueTask.FromResult(Transition(token, id, message => message.MarkPublished(_timeProvider.GetUtcNow())));
    }

    /// <inheritdoc />
    public ValueTask<OutboxTransition> MarkFailedAsync(
        OutboxClaimToken token,
        string id,
        OutboxFailure failure,
        DateTimeOffset? nextAttemptAt,
        bool terminal,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guard.AgainstNull(token);
        Guard.AgainstNullOrWhiteSpace(id);
        Guard.AgainstNull(failure);
        if (!terminal && nextAttemptAt is null)
        {
            throw new ArgumentNullException(nameof(nextAttemptAt), "A retryable failure needs the next attempt time.");
        }

        return ValueTask.FromResult(Transition(
            token,
            id,
            message => message.MarkFailed(_timeProvider.GetUtcNow(), failure, nextAttemptAt, terminal)));
    }

    private static void ValidatePositive(TimeSpan value, string name)
    {
        if (value <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(name, value, "The value must be greater than zero.");
        }
    }

    private static bool IsEligible(OutboxMessage message, DateTimeOffset now) => message.Status switch
    {
        OutboxMessageStatus.Pending => message.NextAttemptAt <= now,
        OutboxMessageStatus.Claimed => message.ClaimLeaseExpiresAt <= now,
        _ => false,
    };

    private int IndexOf(string id) =>
        _messages.FindIndex(message => string.Equals(message.Id, id, StringComparison.Ordinal));

    private OutboxTransition Transition(OutboxClaimToken token, string id, Func<OutboxMessage, OutboxMessage> update)
    {
        lock (_sync)
        {
            int index = IndexOf(id);
            if (index < 0)
            {
                return OutboxTransition.NotFound;
            }

            OutboxMessage current = _messages[index];
            if (current.Status != OutboxMessageStatus.Claimed || current.ClaimToken != token)
            {
                return OutboxTransition.ClaimLost;
            }

            _messages[index] = update(current);
            return OutboxTransition.Applied;
        }
    }
}
