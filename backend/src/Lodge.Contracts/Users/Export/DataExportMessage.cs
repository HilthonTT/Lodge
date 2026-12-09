namespace Lodge.Contracts.Users.Export;

/// <summary>
/// A message in a data export.
/// </summary>
/// <param name="Id">The message identifier.</param>
/// <param name="SentByMe">True when the user sent it.</param>
/// <param name="Type"><c>User</c> or <c>System</c>.</param>
/// <param name="Body">The text (empty for system messages).</param>
/// <param name="SystemEvent">The system event of a system message, or null.</param>
/// <param name="SentOnUtc">When it was sent.</param>
public sealed record DataExportMessage(
    Guid Id,
    bool SentByMe,
    string Type,
    string Body,
    string? SystemEvent,
    DateTime SentOnUtc);
