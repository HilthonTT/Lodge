namespace Lodge.Application.Bookings.Expire;

/// <summary>
/// Expires unanswered booking requests and unpaid reservations.
/// </summary>
public interface IExpireBookingRequestsJob
{
    /// <summary>
    /// Expires the requests older than <see cref="ExpireBookingRequestsOptions.ExpiryHours"/>, the reservations not paid
    /// within <see cref="ExpireBookingRequestsOptions.PaymentHours"/>, and those of either kind whose check-in date has
    /// passed.
    /// </summary>
    /// <returns>The number of expired bookings.</returns>
    Task<int> ExpireAsync(CancellationToken cancellationToken = default);
}
