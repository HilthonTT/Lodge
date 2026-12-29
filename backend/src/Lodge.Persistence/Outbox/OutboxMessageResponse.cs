namespace Lodge.Persistence.Outbox;

/// <summary>
/// The columns of an <see cref="OutboxMessage"/> that <see cref="ProcessOutboxMessagesJob"/> needs.
/// </summary>
/// <param name="Id">The outbox message id.</param>
/// <param name="Content">The outbox message content.</param>
/// <param name="Attempts">The number of failed attempts so far.</param>
internal sealed record OutboxMessageResponse(Guid Id, string Content, int Attempts);
