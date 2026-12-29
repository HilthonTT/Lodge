using Lodge.Domain.Core.Events;

namespace Lodge.Domain.Bookings.Events;

/// <summary>
/// Raised when a booking expires because the host did not respond, or the guest did not pay, in time.
/// </summary>
/// <param name="BookingId">The booking identifier.</param>
public sealed record BookingExpiredDomainEvent(Guid BookingId) : IDomainEvent;
