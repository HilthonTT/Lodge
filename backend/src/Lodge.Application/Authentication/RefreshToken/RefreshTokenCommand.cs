using Lodge.Application.Abstractions.Messaging;
using Lodge.Contracts.Authentication;

namespace Lodge.Application.Authentication.RefreshToken;

/// <summary>
/// Exchanges a refresh token for a new access token and a new refresh token (rotation within the same session). The
/// new access token carries up-to-date claims, e.g. <c>emailVerified</c> after the e-mail address was verified.
/// </summary>
/// <param name="RefreshToken">The current refresh token of the session.</param>
public sealed record RefreshTokenCommand(string RefreshToken) : ICommand<TokenResponse>;
