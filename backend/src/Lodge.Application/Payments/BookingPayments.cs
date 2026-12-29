using Lodge.Application.Abstractions.Data;
using Lodge.Domain.Apartments;
using Lodge.Domain.Bookings;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Payouts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Lodge.Application.Payments;

/// <summary>
/// The money side of the booking lifecycle: confirming a paid booking schedules the host payout, and cancelling a
/// booking adjusts it. Changes are saved by the caller (the unit of work).
/// </summary>
internal sealed partial class BookingPayments(
    IDbContext context,
    IPayoutRepository payoutRepository,
    BookingPricing bookingPricing,
    IDateTimeProvider dateTimeProvider,
    ILogger<BookingPayments> logger)
{
    /// <summary>
    /// Records the payment, confirms the booking and schedules the host payout. Bookings that are already confirmed
    /// or completed are left unchanged (payment providers retry deliveries).
    /// </summary>
    public async Task<Result> ConfirmPaymentAsync(
        Booking booking,
        string paymentIntentId,
        decimal amountPaid,
        CancellationToken cancellationToken)
    {
        if (booking.Status is BookingStatus.Confirmed or BookingStatus.Completed)
        {
            return Result.Success();
        }

        Result confirmed = booking.ConfirmPayment(paymentIntentId, amountPaid, dateTimeProvider.UtcNow);

        if (confirmed.IsFailure)
        {
            return confirmed;
        }

        // Deleted listings keep their bookings, so the query filter is ignored.
        Guid? hostId = await context.Set<Apartment>()
            .IgnoreQueryFilters()
            .Where(apartment => apartment.Id == booking.ApartmentId)
            .Select(apartment => (Guid?)apartment.OwnerId)
            .FirstOrDefaultAsync(cancellationToken);

        if (hostId is null)
        {
            return Result.Failure(ApartmentErrors.NotFound(booking.ApartmentId));
        }

        if (await payoutRepository.GetByBookingIdAsync(booking.Id, cancellationToken) is null)
        {
            payoutRepository.Insert(Payout.Schedule(booking, hostId.Value, bookingPricing.HostServiceFeePercent));
        }

        return Result.Success();
    }

    /// <summary>
    /// Applies a payment reported by the payment provider. A payment that cannot be applied (the booking was cancelled
    /// or already paid, or its price changed after the checkout started) is refunded in full. Repeated reports of the
    /// same payment are ignored.
    /// </summary>
    public async Task<Result> ReceivePaymentAsync(
        Booking booking,
        ReceivedPayment payment,
        CancellationToken cancellationToken)
    {
        if (booking.PaymentIntentId == payment.PaymentIntentId)
        {
            return Result.Success();
        }

        if (booking.Status == BookingStatus.Reserved &&
            payment.Covers(booking.TotalPrice.Amount, booking.TotalPrice.Currency.Code))
        {
            return await ConfirmPaymentAsync(booking, payment.PaymentIntentId, payment.Amount, cancellationToken);
        }

        LogPaymentReturned(logger, payment.PaymentIntentId, booking.Id, booking.Status);
        booking.ReturnPayment(payment.PaymentIntentId, payment.Amount, payment.Currency, dateTimeProvider.UtcNow);

        return Result.Success();
    }

    /// <summary>
    /// Adjusts the payout of a cancelled booking: the host keeps the non-refunded part of the stay minus the host fee,
    /// or the payout is cancelled when nothing is left.
    /// </summary>
    public async Task AdjustPayoutAsync(Booking booking, RefundQuote quote, CancellationToken cancellationToken)
    {
        Payout? payout = await payoutRepository.GetByBookingIdAsync(booking.Id, cancellationToken);

        payout?.AdjustForCancellation(booking.CancelledByHost ? 0 : quote.RetainedStayAmount);
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Returning payment {PaymentIntentId}: it cannot be applied to booking {BookingId} ({Status})")]
    private static partial void LogPaymentReturned(ILogger logger, string paymentIntentId, Guid bookingId, BookingStatus status);
}
