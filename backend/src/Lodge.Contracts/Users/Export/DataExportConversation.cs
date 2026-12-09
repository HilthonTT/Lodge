namespace Lodge.Contracts.Users.Export;

/// <summary>
/// A conversation in a data export.
/// </summary>
/// <param name="Id">The conversation identifier.</param>
/// <param name="ApartmentId">The listing it is about.</param>
/// <param name="ListingName">The listing name.</param>
/// <param name="Role"><c>guest</c> or <c>host</c>: the user's side of the conversation.</param>
/// <param name="OtherParticipantName">The other participant's name.</param>
/// <param name="CreatedOnUtc">When it started.</param>
/// <param name="Messages">The messages, oldest first.</param>
public sealed record DataExportConversation(
    Guid Id,
    Guid ApartmentId,
    string ListingName,
    string Role,
    string OtherParticipantName,
    DateTime CreatedOnUtc,
    List<DataExportMessage> Messages);
