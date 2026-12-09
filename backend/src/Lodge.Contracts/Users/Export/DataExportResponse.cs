using Lodge.Contracts.Notifications;

namespace Lodge.Contracts.Users.Export;

/// <summary>
/// Everything Lodge stores about the current user (<c>GET /users/me/export</c>).
/// </summary>
/// <param name="ExportedOnUtc">When the export was created.</param>
/// <param name="Profile">The account and profile.</param>
/// <param name="Sessions">The signed-in devices, including revoked and expired ones.</param>
/// <param name="Stays">The stays booked as a guest.</param>
/// <param name="ExperienceBookings">The experiences booked as a guest.</param>
/// <param name="Payments">The payments and refunds of the stays and experiences booked as a guest.</param>
/// <param name="ReviewsWritten">The reviews the user wrote (of stays, of guests as a host, of experiences).</param>
/// <param name="ReviewsReceived">The reviews about the user (as a guest) and about their listings and experiences.</param>
/// <param name="Wishlists">The wishlists and their listings.</param>
/// <param name="Conversations">The conversations the user takes part in, with their messages.</param>
/// <param name="Notifications">The notifications.</param>
/// <param name="NotificationPreferences">The notification preferences.</param>
/// <param name="Listings">The listings the user hosts (deleted ones included).</param>
/// <param name="Experiences">The experiences the user hosts (deleted ones included).</param>
/// <param name="Payouts">The payouts to the user as a host.</param>
/// <param name="PayoutAccount">The payout account, or null.</param>
public sealed record DataExportResponse(
    DateTime ExportedOnUtc,
    DataExportProfile Profile,
    List<DataExportSession> Sessions,
    List<DataExportStay> Stays,
    List<DataExportExperienceBooking> ExperienceBookings,
    List<DataExportPayment> Payments,
    List<DataExportReview> ReviewsWritten,
    List<DataExportReview> ReviewsReceived,
    List<DataExportWishlist> Wishlists,
    List<DataExportConversation> Conversations,
    List<DataExportNotification> Notifications,
    NotificationPreferencesDto NotificationPreferences,
    List<DataExportListing> Listings,
    List<DataExportExperience> Experiences,
    List<DataExportPayout> Payouts,
    DataExportPayoutAccount? PayoutAccount);
