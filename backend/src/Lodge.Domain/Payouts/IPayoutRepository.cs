namespace Lodge.Domain.Payouts;

/// <summary>
/// Represents the repository of payouts and payout accounts.
/// </summary>
public interface IPayoutRepository
{
    Task<Payout?> GetByBookingIdAsync(Guid bookingId, CancellationToken cancellationToken = default);

    Task<Payout?> GetByExperienceBookingIdAsync(Guid experienceBookingId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads a payout and locks its row until the transaction ends, so that paying it and adjusting it for a
    /// cancellation cannot overlap.
    /// </summary>
    Task<Payout?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken = default);

    Task<PayoutAccount?> GetAccountByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<PayoutAccount?> GetAccountByExternalIdAsync(string externalAccountId, CancellationToken cancellationToken = default);

    void Insert(Payout payout);

    void InsertAccount(PayoutAccount account);
}
