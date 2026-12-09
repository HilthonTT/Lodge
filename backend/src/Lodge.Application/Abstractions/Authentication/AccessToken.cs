namespace Lodge.Application.Abstractions.Authentication;

/// <summary>
/// A signed access token (JWT).
/// </summary>
/// <param name="Token">The token.</param>
/// <param name="ExpiresOnUtc">When the token expires.</param>
public sealed record AccessToken(string Token, DateTime ExpiresOnUtc);
