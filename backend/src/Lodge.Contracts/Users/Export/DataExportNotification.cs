using System.Text.Json;

namespace Lodge.Contracts.Users.Export;

/// <summary>
/// A notification in a data export.
/// </summary>
public sealed record DataExportNotification(
    Guid Id,
    string Type,
    JsonElement Data,
    string Link,
    DateTime CreatedOnUtc,
    DateTime? ReadOnUtc);
