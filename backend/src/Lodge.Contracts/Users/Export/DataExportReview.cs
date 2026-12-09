namespace Lodge.Contracts.Users.Export;

/// <summary>
/// A review in a data export.
/// </summary>
/// <param name="Id">The review identifier.</param>
/// <param name="Kind"><c>stay</c> (a guest reviewed a listing), <c>guest</c> (a host reviewed a guest) or <c>experience</c>.</param>
/// <param name="Subject">What was reviewed: the listing, the experience or the guest's name.</param>
/// <param name="AuthorName">Who wrote it.</param>
/// <param name="Rating">The rating (1 to 5).</param>
/// <param name="Comment">The comment.</param>
/// <param name="IsPublished">Whether it is published.</param>
/// <param name="CreatedOnUtc">When it was written.</param>
/// <param name="HostReply">The host's public reply (stay reviews), or null.</param>
public sealed record DataExportReview(
    Guid Id,
    string Kind,
    string Subject,
    string AuthorName,
    int Rating,
    string Comment,
    bool IsPublished,
    DateTime CreatedOnUtc,
    string? HostReply);
