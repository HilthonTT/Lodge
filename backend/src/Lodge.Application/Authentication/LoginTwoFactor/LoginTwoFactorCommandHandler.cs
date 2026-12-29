using Lodge.Application.Abstractions.Authentication;
using Lodge.Application.Abstractions.Caching;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Application.Authentication.Sessions;
using Lodge.Application.Users.TwoFactor;
using Lodge.Contracts.Authentication;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Users;

namespace Lodge.Application.Authentication.LoginTwoFactor;

internal sealed class LoginTwoFactorCommandHandler(
    IJwtProvider jwtProvider,
    IUserRepository userRepository,
    TwoFactorCodeVerifier codeVerifier,
    IAttemptCounter attemptCounter,
    ISessionService sessionService) : ICommandHandler<LoginTwoFactorCommand, TokenResponse>
{
    /// <summary>
    /// Failed attempts allowed per user within <see cref="AttemptWindow"/>, so codes cannot be brute-forced.
    /// </summary>
    internal const int MaxAttempts = 5;

    internal static readonly TimeSpan AttemptWindow = TimeSpan.FromMinutes(10);

    public async Task<Result<TokenResponse>> Handle(LoginTwoFactorCommand request, CancellationToken cancellationToken)
    {
        TwoFactorChallenge? challenge = await jwtProvider.ValidateTwoFactorChallengeAsync(request.TwoFactorToken);

        if (challenge is null)
        {
            return Result.Failure<TokenResponse>(AuthenticationErrors.InvalidTwoFactorToken);
        }

        // Counted per user, not per challenge: otherwise logging in again would hand out a fresh set of attempts.
        // Counted before the code is checked, so parallel guesses cannot get past the limit together.
        string attemptsKey = $"two-factor:{challenge.UserId}";

        if (await attemptCounter.IncrementAsync(attemptsKey, AttemptWindow, cancellationToken) > MaxAttempts)
        {
            return Result.Failure<TokenResponse>(AuthenticationErrors.InvalidTwoFactorToken);
        }

        User? user = await userRepository.GetByIdAsync(challenge.UserId, cancellationToken);

        if (user is null || !user.TwoFactorEnabled)
        {
            return Result.Failure<TokenResponse>(AuthenticationErrors.InvalidTwoFactorToken);
        }

        bool verified = !string.IsNullOrWhiteSpace(request.Code)
            ? codeVerifier.VerifyAndRecordTotp(user, request.Code)
            : await codeVerifier.UseRecoveryCodeAsync(user, request.RecoveryCode, cancellationToken);

        if (!verified)
        {
            return Result.Failure<TokenResponse>(AuthenticationErrors.InvalidTwoFactorCode);
        }

        await attemptCounter.ResetAsync(attemptsKey, cancellationToken);

        return sessionService.Start(user);
    }
}
