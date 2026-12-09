namespace Lodge.Contracts.Authentication;

/// <summary>
/// Exchanges a refresh token for new tokens.
/// </summary>
/// <param name="RefreshToken">The refresh token returned by the login or the previous refresh.</param>
public sealed record RefreshTokenRequest(string RefreshToken);
