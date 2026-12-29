using Lodge.Application.Payments;
using Lodge.Domain.Core.Primitives;
using Microsoft.Extensions.Options;
using Stripe.Checkout;

namespace Lodge.Application.Stripe;

/// <summary>
/// What a guest pays for in a Stripe Checkout session.
/// </summary>
/// <param name="BookingId">The booking or experience booking.</param>
/// <param name="CustomerEmail">The guest's e-mail address.</param>
/// <param name="Amount">The total price.</param>
/// <param name="Currency">The ISO code of the currency.</param>
/// <param name="ProductName">The name shown on the payment page.</param>
/// <param name="Description">The description shown on the payment page.</param>
/// <param name="Metadata">Sent back with the webhook, which finds the booking with it.</param>
internal sealed record CheckoutItem(
    Guid BookingId,
    string CustomerEmail,
    decimal Amount,
    string Currency,
    string ProductName,
    string Description,
    Dictionary<string, string> Metadata);

/// <summary>
/// Creates Stripe Checkout sessions.
/// </summary>
internal sealed class StripeCheckoutSessions(
    StripeClientProvider stripeClientProvider,
    IOptions<StripeOptions> options,
    IDateTimeProvider dateTimeProvider)
{
    /// <summary>
    /// Stripe keeps sessions open for a day by default and accepts no less than 30 minutes. A short lifetime limits
    /// payments for bookings that were cancelled or changed in the meantime; the guest can always start a new checkout.
    /// </summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(35);

    public bool IsConfigured => stripeClientProvider.IsConfigured;

    /// <summary>
    /// Creates a session and returns the URL of its payment page.
    /// </summary>
    public async Task<string> CreateAsync(CheckoutItem item, CancellationToken cancellationToken)
    {
        string returnUrl = options.Value.ReturnUrl;

        Session session = await new SessionService(stripeClientProvider.Client).CreateAsync(
            new SessionCreateOptions
            {
                Mode = "payment",
                SuccessUrl = returnUrl,
                CancelUrl = returnUrl,
                BillingAddressCollection = "auto",
                CustomerEmail = item.CustomerEmail,
                ClientReferenceId = item.BookingId.ToString(),
                ExpiresAt = dateTimeProvider.UtcNow.Add(Lifetime),
                LineItems =
                [
                    new SessionLineItemOptions
                    {
                        Quantity = 1,
                        PriceData = new SessionLineItemPriceDataOptions
                        {
                            Currency = item.Currency.ToLowerInvariant(),
                            UnitAmount = StripePaymentGateway.ToMinorUnits(item.Amount),
                            ProductData = new SessionLineItemPriceDataProductDataOptions
                            {
                                Name = item.ProductName,
                                Description = item.Description,
                            },
                        },
                    },
                ],
                Metadata = item.Metadata,
            },
            cancellationToken: cancellationToken);

        return session.Url;
    }
}
