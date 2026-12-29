using Lodge.Application.Abstractions.Data;
using Lodge.Application.Payments;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Payouts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using StripeException = Stripe.StripeException;

namespace Lodge.Application.Payouts;

internal sealed partial class PayDuePayoutsJob(
    IDbContext context,
    IUnitOfWork unitOfWork,
    IPayoutRepository payoutRepository,
    PaymentGateways paymentGateways,
    IDateTimeProvider dateTimeProvider,
    ILogger<PayDuePayoutsJob> logger) : IPayDuePayoutsJob
{
    public Task<int> PayDueAsync(CancellationToken cancellationToken = default) => PayAsync(null, cancellationToken);

    public Task<int> PayDueForHostAsync(Guid hostId, CancellationToken cancellationToken = default) =>
        PayAsync(hostId, cancellationToken);

    private async Task<int> PayAsync(Guid? hostId, CancellationToken cancellationToken)
    {
        DateTime utcNow = dateTimeProvider.UtcNow;
        DateOnly today = DateOnly.FromDateTime(utcNow);

        IQueryable<Payout> query = context.Set<Payout>()
            .Where(payout => (payout.Status == PayoutStatus.Scheduled || payout.Status == PayoutStatus.OnHold) &&
                             payout.ScheduledFor <= today);

        if (hostId.HasValue)
        {
            query = query.Where(payout => payout.HostId == hostId.Value);
        }

        Guid[] payoutIds = await query
            .OrderBy(payout => payout.ScheduledFor)
            .Select(payout => payout.Id)
            .ToArrayAsync(cancellationToken);

        int paid = 0;

        foreach (Guid payoutId in payoutIds)
        {
            if (await PayAsync(payoutId, utcNow, cancellationToken))
            {
                paid++;
            }
        }

        if (payoutIds.Length > 0)
        {
            LogPaid(logger, paid, payoutIds.Length);
        }

        return paid;
    }

    /// <summary>
    /// Pays one payout in its own transaction, so a crash never loses track of the transfers made before it (the
    /// idempotency key covers the current one). The row stays locked meanwhile: a cancellation waits for the outcome.
    /// </summary>
    private async Task<bool> PayAsync(Guid payoutId, DateTime utcNow, CancellationToken cancellationToken)
    {
        await using IDbContextTransaction transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        Payout? payout = await payoutRepository.GetForUpdateAsync(payoutId, cancellationToken);

        // Paid by another instance or cancelled since the list was read.
        if (payout is null || !payout.IsDue(DateOnly.FromDateTime(utcNow)))
        {
            return false;
        }

        PayoutAccount? account = await payoutRepository.GetAccountByUserIdAsync(payout.HostId, cancellationToken);
        bool paid = false;

        if (account is not { CanReceivePayouts: true })
        {
            payout.PutOnHold();
        }
        else
        {
            try
            {
                string transferId = await paymentGateways.For(account.ExternalAccountId).TransferAsync(
                    payout.Amount.Amount,
                    payout.Amount.Currency.Code,
                    account.ExternalAccountId,
                    payout.Id.ToString(),
                    cancellationToken);

                paid = payout.MarkPaid(transferId, utcNow).IsSuccess;
            }
            catch (Exception exception) when (PaymentFailures.IsTransient(exception, cancellationToken))
            {
                LogPayoutPostponed(logger, exception, payout.Id);
                return false;
            }
            catch (StripeException exception)
            {
                LogPayoutFailed(logger, exception, payout.Id);
                payout.MarkFailed(exception.Message);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return paid;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Payout {PayoutId} could not be sent now; the next run tries again")]
    private static partial void LogPayoutPostponed(ILogger logger, Exception exception, Guid payoutId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Payout {PayoutId} failed")]
    private static partial void LogPayoutFailed(ILogger logger, Exception exception, Guid payoutId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Paid {Paid} of {Due} due payouts")]
    private static partial void LogPaid(ILogger logger, int paid, int due);
}
