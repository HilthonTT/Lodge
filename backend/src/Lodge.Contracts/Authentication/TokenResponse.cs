namespace Lodge.Contracts.Authentication;

/// <summary>
/// The tokens of a signed-in session.
/// </summary>
/// <param name="Token">The access token (JWT). Its <c>sid</c> claim identifies the session.</param>
/// <param name="RefreshToken">
/// The opaque refresh token. Exchange it at <c>POST /authentication/refresh-token</c> for new tokens; every refresh
/// rotates it, so the previous one stops working.
/// </param>
/// <param name="ExpiresOnUtc">When the access token expires.</param>
public sealed record TokenResponse(string Token, string RefreshToken, DateTime ExpiresOnUtc);
