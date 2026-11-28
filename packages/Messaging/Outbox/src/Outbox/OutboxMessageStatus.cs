namespace Atya.Messaging.Outbox;

/// <summary>
/// Describes the lifecycle state of an outbox message.
/// </summary>
public enum OutboxMessageStatus
{
    /// <summary>
    /// The message is waiting to be claimed. It becomes eligible when its next-attempt time has passed.
    /// </summary>
    Pending = 0,

    /// <summary>
    /// The message was published successfully.
    /// </summary>
    Published = 1,

    /// <summary>
    /// The message failed terminally and will not be retried.
    /// </summary>
    Failed = 2,

    /// <summary>
    /// A relay holds a claim on the message until its lease expires.
    /// </summary>
    Claimed = 3,
}
