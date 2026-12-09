namespace Lodge.Contracts.Authentication;

/// <summary>
/// The result of a password login. When the user has two-factor authentication enabled, <see cref="Token"/> and
/// <see cref="RefreshToken"/> are null, <see cref="RequiresTwoFactor"/> is true and <see cref="TwoFactorToken"/> must
/// be exchanged for tokens at <c>POST /authentication/login/two-factor</c>.
/// </summary>
/// <param name="Token">The access token, or null when a second factor is required.</param>
/// <param name="RefreshToken">The refresh token, or null when a second factor is required.</param>
/// <param name="ExpiresOnUtc">When the access token expires, or null when a second factor is required.</param>
/// <param name="RequiresTwoFactor">True when a second factor is required.</param>
/// <param name="TwoFactorToken">The short-lived (5 minute) two-factor challenge token, or null.</param>
public sealed record LoginResponse(
    string? Token,
    string? RefreshToken,
    DateTime? ExpiresOnUtc,
    bool RequiresTwoFactor,
    string? TwoFactorToken)
{
    public static LoginResponse WithTokens(TokenResponse tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);

        return new(tokens.Token, tokens.RefreshToken, tokens.ExpiresOnUtc, false, null);
    }

    public static LoginResponse WithTwoFactorChallenge(string twoFactorToken) => new(null, null, null, true, twoFactorToken);
}
