using Lodge.Domain.Core.Primitives;

namespace Lodge.Application.Core.Errors;

/// <summary>
/// Errors of the account deletion. The "Has..." errors list what has to be settled before the account can go.
/// </summary>
public static class AccountErrors
{
    public static readonly Error ConfirmationMismatch = Error.Problem(
        "Account.ConfirmationMismatch",
        "Type the e-mail address of your account to confirm the deletion.");

    public static readonly Error HasUpcomingStays = Error.Conflict(
        "Account.HasUpcomingStays",
        "You have upcoming or ongoing stays, or open booking requests. Cancel them, or wait until they are over, " +
        "before deleting your account.");

    public static readonly Error HasUpcomingExperienceBookings = Error.Conflict(
        "Account.HasUpcomingExperienceBookings",
        "You have upcoming or ongoing experience bookings. Cancel them, or wait until they are over, " +
        "before deleting your account.");

    public static readonly Error HasUpcomingHostedStays = Error.Conflict(
        "Account.HasUpcomingHostedStays",
        "Guests have upcoming or ongoing stays, or open booking requests, at your listings. Settle them before " +
        "deleting your account.");

    public static readonly Error HasUpcomingHostedExperienceBookings = Error.Conflict(
        "Account.HasUpcomingHostedExperienceBookings",
        "Guests have upcoming or ongoing bookings of your experiences. Settle them before deleting your account.");

    public static readonly Error HasPendingPayouts = Error.Conflict(
        "Account.HasPendingPayouts",
        "You have payouts that have not been paid yet (scheduled or on hold). Wait until they are paid before " +
        "deleting your account.");
}
