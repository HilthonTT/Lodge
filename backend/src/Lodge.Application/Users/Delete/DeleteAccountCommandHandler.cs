using Lodge.Application.Abstractions.Authentication;
using Lodge.Application.Abstractions.Caching;
using Lodge.Application.Abstractions.Data;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Application.Abstractions.Notifications;
using Lodge.Application.Abstractions.Storage;
using Lodge.Application.Authentication.Sessions;
using Lodge.Application.Core.Errors;
using Lodge.Application.Users.TwoFactor;
using Lodge.Contracts.Emails;
using Lodge.Domain.Apartments;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Experiences;
using Lodge.Domain.Notifications;
using Lodge.Domain.Users;
using Lodge.Domain.Wishlists;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Lodge.Application.Users.Delete;

/// <summary>
/// Deletes the current user's account once they have confirmed it (password, or the e-mail address for accounts
/// without one, plus a TOTP code when two-factor authentication is on) and nothing blocks it
/// (<see cref="AccountDeletionGuard"/>). Then:
/// <list type="number">
/// <item>their listings and experiences are deleted (unlisted; bookings and reviews are kept);</item>
/// <item>their wishlists, external logins and recovery codes are removed, open e-mail links are invalidated and
/// notifications are switched off;</item>
/// <item>every session is revoked;</item>
/// <item>a confirmation is e-mailed to the current address;</item>
/// <item>the user is anonymized and marked as deleted (<see cref="User.Delete"/>) and the avatar is removed.</item>
/// </list>
/// Bookings, payments, payouts, reviews and messages stay for the records; they now show "Deleted user".
/// </summary>
internal sealed partial class DeleteAccountCommandHandler(
    IUserIdentifierProvider userIdentifierProvider,
    IUserRepository userRepository,
    IPasswordHashChecker passwordHashChecker,
    TwoFactorCodeVerifier codeVerifier,
    AccountDeletionGuard deletionGuard,
    IDbContext context,
    IUserTokenRepository userTokenRepository,
    ISessionService sessionService,
    IBlobService blobService,
    IEmailNotificationService emailNotificationService,
    ICacheInvalidator cacheInvalidator,
    IDateTimeProvider dateTimeProvider,
    ILogger<DeleteAccountCommandHandler> logger) : ICommandHandler<DeleteAccountCommand>
{
    public async Task<Result> Handle(DeleteAccountCommand request, CancellationToken cancellationToken)
    {
        Guid userId = userIdentifierProvider.UserId;

        User? user = await userRepository.GetByIdAsync(userId, cancellationToken);

        if (user is null)
        {
            return Result.Failure(UserErrors.NotFound(userId));
        }

        Result confirmed = Confirm(user, request);

        if (confirmed.IsFailure)
        {
            return confirmed;
        }

        Result allowed = await deletionGuard.EnsureCanDeleteAsync(user.Id, cancellationToken);

        if (allowed.IsFailure)
        {
            return allowed;
        }

        DateTime utcNow = dateTimeProvider.UtcNow;

        // Captured before the user is anonymized.
        var confirmationEmail = new AccountDeletedEmail(user.Email.Value, user.FullName);
        Guid? avatarId = user.ImageId;

        await DeleteListingsAsync(user.Id, utcNow, cancellationToken);
        await DeleteExperiencesAsync(user.Id, utcNow, cancellationToken);
        await RemovePersonalRecordsAsync(user, utcNow, cancellationToken);
        await TurnOffNotificationsAsync(user.Id, utcNow, cancellationToken);

        await sessionService.RevokeAllAsync(user.Id, exceptSessionId: null, cancellationToken);

        await SendConfirmationAsync(user.Id, confirmationEmail, cancellationToken);

        user.Delete(utcNow);

        if (avatarId is Guid imageId)
        {
            await blobService.DeleteAsync(imageId, cancellationToken);
        }

        return Result.Success();
    }

    private Result Confirm(User user, DeleteAccountCommand request)
    {
        if (user.HasPassword)
        {
            if (!user.VerifyPasswordHash(request.Password ?? string.Empty, passwordHashChecker))
            {
                return Result.Failure(UserErrors.InvalidCurrentPassword);
            }
        }
        else if (!string.Equals(request.Confirmation?.Trim(), user.Email.Value, StringComparison.OrdinalIgnoreCase))
        {
            // Social-only accounts have no password: typing the account's e-mail address confirms the intent.
            return Result.Failure(AccountErrors.ConfirmationMismatch);
        }

        if (user.TwoFactorEnabled && !codeVerifier.VerifyAndRecordTotp(user, request.Code))
        {
            return Result.Failure(TwoFactorErrors.InvalidCode);
        }

        return Result.Success();
    }

    private async Task DeleteListingsAsync(Guid userId, DateTime utcNow, CancellationToken cancellationToken)
    {
        List<Apartment> apartments = await context.Set<Apartment>()
            .Where(apartment => apartment.OwnerId == userId)
            .ToListAsync(cancellationToken);

        foreach (Apartment apartment in apartments)
        {
            apartment.Delete(utcNow);

            cacheInvalidator.InvalidateOnCommit(CacheKeys.Apartments.GetById(apartment.Id));
        }
    }

    private async Task DeleteExperiencesAsync(Guid userId, DateTime utcNow, CancellationToken cancellationToken)
    {
        List<Experience> experiences = await context.Set<Experience>()
            .Where(experience => experience.HostId == userId)
            .ToListAsync(cancellationToken);

        foreach (Experience experience in experiences)
        {
            experience.SetListed(false);
            experience.Deleted = true;
            experience.DeletedOnUtc = utcNow;
        }
    }

    private async Task RemovePersonalRecordsAsync(User user, DateTime utcNow, CancellationToken cancellationToken)
    {
        DbSet<Wishlist> wishlists = context.Set<Wishlist>();
        wishlists.RemoveRange(await wishlists.Where(wishlist => wishlist.UserId == user.Id).ToListAsync(cancellationToken));

        // A new social login with the same provider account creates a fresh account.
        DbSet<ExternalLogin> externalLogins = context.Set<ExternalLogin>();
        externalLogins.RemoveRange(await externalLogins.Where(login => login.UserId == user.Id).ToListAsync(cancellationToken));

        await codeVerifier.RemoveRecoveryCodesAsync(user, cancellationToken);

        foreach (UserTokenPurpose purpose in Enum.GetValues<UserTokenPurpose>())
        {
            foreach (UserToken token in await userTokenRepository.GetUsableAsync(user.Id, purpose, utcNow, cancellationToken))
            {
                token.Consume(utcNow);
            }
        }
    }

    // Nothing is sent to the anonymized (undeliverable) address any more, e.g. when someone replies to an old
    // conversation.
    private async Task TurnOffNotificationsAsync(Guid userId, DateTime utcNow, CancellationToken cancellationToken)
    {
        DbSet<NotificationPreferences> set = context.Set<NotificationPreferences>();

        NotificationPreferences? preferences = await set.FirstOrDefaultAsync(
            existing => existing.Id == userId,
            cancellationToken);

        if (preferences is null)
        {
            preferences = NotificationPreferences.CreateDefault(userId);
            set.Add(preferences);
        }

        preferences.SetEmail(messages: false, reservations: false, reviews: false, payouts: false, reminders: false);
        preferences.SetInApp(messages: false, reservations: false, reviews: false, payouts: false, reminders: false);
        preferences.Touch(utcNow);
    }

    // Sent directly (not through the outbox) so the original address never ends up in the database again.
    private async Task SendConfirmationAsync(Guid userId, AccountDeletedEmail email, CancellationToken cancellationToken)
    {
        try
        {
            await emailNotificationService.SendAccountDeletedEmailAsync(email, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The deletion must not depend on the mail server.
            LogEmailFailed(logger, exception, userId);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to send the account deletion e-mail to user {UserId}")]
    private static partial void LogEmailFailed(ILogger logger, Exception exception, Guid userId);
}
