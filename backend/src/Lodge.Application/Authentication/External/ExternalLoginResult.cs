namespace Lodge.Application.Authentication.External;

/// <summary>
/// The outcome of a successful social login: either the tokens of a new session or (with 2FA) a two-factor challenge
/// token.
/// </summary>
public sealed record ExternalLoginResult(string? Token, string? RefreshToken, string? TwoFactorToken, string ReturnUrl);
