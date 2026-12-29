namespace Lodge.Application.Payments;

/// <summary>
/// A payment reported by the payment provider.
/// </summary>
/// <param name="PaymentIntentId">The provider's payment id.</param>
/// <param name="Amount">The amount paid.</param>
/// <param name="Currency">The ISO code of the currency (any casing).</param>
internal sealed record ReceivedPayment(string PaymentIntentId, decimal Amount, string Currency)
{
    public bool Covers(decimal price, string currency) =>
        Amount == price && string.Equals(Currency, currency, StringComparison.OrdinalIgnoreCase);
}
