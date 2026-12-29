using System.Net;
using Stripe;

namespace Lodge.Application.Payments;

/// <summary>
/// Classifies the exceptions of payment provider calls.
/// </summary>
internal static class PaymentFailures
{
    private const string AlreadyRefundedCode = "charge_already_refunded";

    /// <summary>
    /// Whether the outcome is unknown or temporary (network trouble, timeouts, rate limits, provider errors), so the
    /// call should be repeated with the same idempotency key rather than recorded as failed.
    /// </summary>
    public static bool IsTransient(Exception exception, CancellationToken cancellationToken) => exception switch
    {
        StripeException stripe => (int)stripe.HttpStatusCode is 0 or >= 500 ||
                                  stripe.HttpStatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.Conflict,
        HttpRequestException => true,
        OperationCanceledException => !cancellationToken.IsCancellationRequested,
        _ => false,
    };

    public static bool IsAlreadyRefunded(StripeException exception) =>
        exception.StripeError?.Code == AlreadyRefundedCode;
}
