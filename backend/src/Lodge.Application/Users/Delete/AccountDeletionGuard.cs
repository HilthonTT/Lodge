using System.Linq.Expressions;
using Lodge.Application.Abstractions.Data;
using Lodge.Application.Core.Errors;
using Lodge.Domain.Apartments;
using Lodge.Domain.Bookings;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Experiences;
using Lodge.Domain.Payouts;
using Microsoft.EntityFrameworkCore;

namespace Lodge.Application.Users.Delete;

/// <summary>
/// Decides whether an account can be deleted. It cannot while anything is still going to happen or owed:
/// <list type="bullet">
/// <item>stays as a guest that are requested, reserved or confirmed and not over yet;</item>
/// <item>experience bookings as a guest that are reserved or confirmed and whose session has not ended;</item>
/// <item>the same at the user's listings and experiences, as a host;</item>
/// <item>payouts to the user that are scheduled or on hold.</item>
/// </list>
/// Past, cancelled and completed bookings don't block: they are kept for the records.
/// </summary>
internal sealed class AccountDeletionGuard(IDbContext context, IDateTimeProvider dateTimeProvider)
{
    private static readonly BookingStatus[] UpcomingStayStatuses = [.. BookingStatuses.Upcoming];

    private static readonly ExperienceBookingStatus[] ActiveExperienceStatuses =
    [
        ExperienceBookingStatus.Reserved,
        ExperienceBookingStatus.Confirmed,
    ];

    private static readonly PayoutStatus[] PendingPayoutStatuses = [PayoutStatus.Scheduled, PayoutStatus.OnHold];

    public async Task<Result> EnsureCanDeleteAsync(Guid userId, CancellationToken cancellationToken)
    {
        DateTime utcNow = dateTimeProvider.UtcNow;
        DateOnly today = DateOnly.FromDateTime(utcNow);

        // A stay is over on its check-out day.
        IQueryable<Booking> upcomingStays = context.Set<Booking>()
            .Where(booking => UpcomingStayStatuses.Contains(booking.Status) && booking.Duration.End > today);

        if (await upcomingStays.AnyAsync(booking => booking.UserId == userId, cancellationToken))
        {
            return Result.Failure(AccountErrors.HasUpcomingStays);
        }

        if (await HasActiveExperienceBookingsAsync(booking => booking.GuestId == userId, utcNow, cancellationToken))
        {
            return Result.Failure(AccountErrors.HasUpcomingExperienceBookings);
        }

        // Deleted listings and experiences cannot have upcoming bookings: deleting them is refused while they do.
        IQueryable<Apartment> ownedApartments = context.Set<Apartment>()
            .Where(apartment => apartment.OwnerId == userId);

        if (await upcomingStays.AnyAsync(
                booking => ownedApartments.Any(apartment => apartment.Id == booking.ApartmentId),
                cancellationToken))
        {
            return Result.Failure(AccountErrors.HasUpcomingHostedStays);
        }

        IQueryable<Experience> hostedExperiences = context.Set<Experience>()
            .Where(experience => experience.HostId == userId);

        if (await HasActiveExperienceBookingsAsync(
                booking => hostedExperiences.Any(experience => experience.Id == booking.ExperienceId),
                utcNow,
                cancellationToken))
        {
            return Result.Failure(AccountErrors.HasUpcomingHostedExperienceBookings);
        }

        if (await context.Set<Payout>().AnyAsync(
                payout => payout.HostId == userId && PendingPayoutStatuses.Contains(payout.Status),
                cancellationToken))
        {
            return Result.Failure(AccountErrors.HasPendingPayouts);
        }

        return Result.Success();
    }

    private async Task<bool> HasActiveExperienceBookingsAsync(
        Expression<Func<ExperienceBooking, bool>> filter,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        // Sessions last at most a day, so only bookings that started since then can still be going on.
        DateTime earliestStart = utcNow.AddMinutes(-Experience.MaxDurationMinutes);

        var sessions = await context.Set<ExperienceBooking>()
            .Where(filter)
            .Where(booking => ActiveExperienceStatuses.Contains(booking.Status) && booking.SessionStartsAtUtc > earliestStart)
            .Join(
                context.Set<Experience>(),
                booking => booking.ExperienceId,
                experience => experience.Id,
                (booking, experience) => new { booking.SessionStartsAtUtc, experience.DurationMinutes })
            .ToListAsync(cancellationToken);

        return sessions.Exists(session => session.SessionStartsAtUtc.AddMinutes(session.DurationMinutes) > utcNow);
    }
}
