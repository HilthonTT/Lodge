namespace Lodge.Persistence.Outbox;

/// <summary>
/// Represents the outbox message entity.
/// </summary>
/// <param name="Id">The outbox message id.</param>
/// <param name="Name">The outbox message name.</param>
/// <param name="Content">The outbox message content.</param>
/// <param name="CreatedOnUtc">The outbox message created date time in UTC.</param>
/// <param name="ProcessedOnUtc">
/// When the message was dispatched, or given up on after <see cref="OutboxOptions.MaxAttempts"/> failures (then
/// <paramref name="Error"/> is set). Null while it is waiting.
/// </param>
/// <param name="Error">The error of the last failed attempt; cleared when a later attempt succeeds.</param>
/// <param name="Attempts">The number of failed attempts.</param>
/// <param name="NextAttemptOnUtc">The earliest time of the next attempt after a failure.</param>
internal sealed record OutboxMessage(
    Guid Id,
    string Name,
    string Content,
    DateTime CreatedOnUtc,
    DateTime? ProcessedOnUtc = null,
    string? Error = null,
    int Attempts = 0,
    DateTime? NextAttemptOnUtc = null);
