using Lodge.Application.Abstractions.Data;
using Lodge.Domain.Bookings;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Experiences;
using Microsoft.Extensions.Logging;
using Stripe;

namespace Lodge.Application.Payments;

internal sealed partial class RefundProcessor(
    IBookingRepository bookingRepository,
    IExperienceRepository experienceRepository,
    IUnitOfWork unitOfWork,
    PaymentGateways paymentGateways,
    IDateTimeProvider dateTimeProvider,
    ILogger<RefundProcessor> logger) : IRefundProcessor
{
    public async Task ProcessAsync(Guid bookingId, CancellationToken cancellationToken = default)
    {
        Booking? booking = await bookingRepository.GetByIdAsync(bookingId, cancellationToken);

        if (booking is not { RefundStatus: RefundStatus.Pending, PaymentIntentId: not null, RefundAmount: > 0 })
        {
            return;
        }

        string? refundId = await TryRefundAsync(
            booking.PaymentIntentId,
            booking.RefundAmount.Value,
            booking.TotalPrice.Currency.Code,
            booking.Id.ToString(),
            cancellationToken);

        if (refundId is null)
        {
            booking.MarkRefundFailed();
        }
        else
        {
            booking.MarkRefundSucceeded(refundId, dateTimeProvider.UtcNow);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task ProcessExperienceAsync(Guid experienceBookingId, CancellationToken cancellationToken = default)
    {
        ExperienceBooking? booking = await experienceRepository.GetBookingAsync(experienceBookingId, cancellationToken);

        if (booking is not { RefundStatus: RefundStatus.Pending, PaymentIntentId: not null, RefundAmount: > 0 })
        {
            return;
        }

        string? refundId = await TryRefundAsync(
            booking.PaymentIntentId,
            booking.RefundAmount.Value,
            booking.Currency,
            $"experience-{booking.Id}",
            cancellationToken);

        if (refundId is null)
        {
            booking.MarkRefundFailed();
        }
        else
        {
            booking.MarkRefundSucceeded(refundId, dateTimeProvider.UtcNow);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task ProcessUnappliedPaymentAsync(
        string paymentIntentId,
        decimal amount,
        string currency,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await paymentGateways.For(paymentIntentId).RefundAsync(
                paymentIntentId,
                amount,
                currency,
                $"unapplied-{paymentIntentId}",
                cancellationToken);

            LogUnappliedPaymentRefunded(logger, paymentIntentId);
        }
        catch (StripeException exception) when (PaymentFailures.IsAlreadyRefunded(exception))
        {
            // The event was delivered again after Stripe forgot the idempotency key.
        }
    }

    /// <summary>
    /// Sends a refund.
    /// </summary>
    /// <returns>The refund id, or null when the provider rejected the refund. Transient failures are thrown, so the
    /// message is delivered again and the refund stays pending.</returns>
    private async Task<string?> TryRefundAsync(
        string paymentIntentId,
        decimal amount,
        string currency,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        try
        {
            return await paymentGateways.For(paymentIntentId).RefundAsync(
                paymentIntentId,
                amount,
                currency,
                idempotencyKey,
                cancellationToken);
        }
        catch (StripeException exception) when (!PaymentFailures.IsTransient(exception, cancellationToken))
        {
            LogRefundFailed(logger, exception, paymentIntentId);

            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The refund of payment {PaymentIntentId} was rejected")]
    private static partial void LogRefundFailed(ILogger logger, Exception exception, string paymentIntentId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Refunded the unapplied payment {PaymentIntentId}")]
    private static partial void LogUnappliedPaymentRefunded(ILogger logger, string paymentIntentId);
}
