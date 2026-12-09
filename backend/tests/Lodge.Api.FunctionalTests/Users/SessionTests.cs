using System.Net;
using System.Net.Http.Json;
using Lodge.Api.FunctionalTests.Abstractions;
using Lodge.Api.FunctionalTests.Extensions;
using Lodge.Contracts.Authentication;
using Lodge.Contracts.Emails;
using Lodge.Contracts.Users;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Lodge.Api.FunctionalTests.Users;

/// <summary>
/// Sign-in sessions: refresh token rotation, logout, the list of signed-in devices and revocation.
/// </summary>
public class SessionTests(FunctionalTestWebAppFactory factory) : BaseFunctionalTest(factory)
{
    private const string ChromeOnWindows =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private const string NewPassword = "N3w-Passw0rd!";

    [Fact]
    public async Task Login_Should_StartASession_ThatIsListedAsCurrent()
    {
        (_, _, string email, TokenResponse registered) = await RegisterWithTokensAsync();

        TokenResponse second = await LoginWithAsync(email, ChromeOnWindows);
        (HttpClient secondClient, _) = Authenticate(second);

        second.RefreshToken.Should().NotBeNullOrWhiteSpace().And.NotBe(registered.RefreshToken);
        second.ExpiresOnUtc.Should().BeAfter(DateTime.UtcNow);
        SessionIdOf(second).Should().NotBe(SessionIdOf(registered));

        List<SessionResponse>? sessions = await secondClient.GetFromJsonAsync<List<SessionResponse>>("api/v1/users/me/sessions");

        sessions.Should().HaveCount(2);
        SessionResponse current = sessions!.Should().ContainSingle(session => session.IsCurrent).Subject;
        current.Id.Should().Be(SessionIdOf(second));
        current.Device.Should().Be("Chrome on Windows");
        current.UserAgent.Should().Be(ChromeOnWindows);
        current.ExpiresOnUtc.Should().BeAfter(current.LastUsedOnUtc);
        sessions.Should().Contain(session => session.Id == SessionIdOf(registered) && !session.IsCurrent);
    }

    [Fact]
    public async Task Refresh_Should_RotateTheRefreshToken_WithinTheSameSession()
    {
        (_, _, _, TokenResponse tokens) = await RegisterWithTokensAsync();

        HttpResponseMessage refreshed = await RefreshAsync(tokens.RefreshToken);
        refreshed.StatusCode.Should().Be(HttpStatusCode.OK);
        TokenResponse next = await refreshed.GetTokenAsync();

        next.RefreshToken.Should().NotBe(tokens.RefreshToken);
        SessionIdOf(next).Should().Be(SessionIdOf(tokens));

        // The rotated token cannot be used again; the new one can.
        await ShouldBeInvalidRefreshTokenAsync(await RefreshAsync(tokens.RefreshToken));
        (await RefreshAsync(next.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.OK);

        await ShouldBeInvalidRefreshTokenAsync(await RefreshAsync("not-a-refresh-token"));

        HttpResponseMessage missing = await RefreshAsync(string.Empty);
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await missing.GetProblemDetailsAsync()).Errors.Select(error => error.Code)
            .Should().Contain("RefreshToken.RefreshTokenIsRequired");
    }

    [Fact]
    public async Task Logout_Should_EndTheSession_AndRejectItsAccessToken()
    {
        (HttpClient client, _, _, TokenResponse tokens) = await RegisterWithTokensAsync();
        (await client.GetAsync("api/v1/users/auth")).StatusCode.Should().Be(HttpStatusCode.OK);

        // Anonymous: the refresh token is enough.
        HttpResponseMessage logout = await HttpClient.PostAsJsonAsync(
            "api/v1/authentication/logout", new LogoutRequest(tokens.RefreshToken));

        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetAsync("api/v1/users/auth")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await ShouldBeInvalidRefreshTokenAsync(await RefreshAsync(tokens.RefreshToken));

        // Signing out again (or an unknown token) is not an error.
        (await HttpClient.PostAsJsonAsync("api/v1/authentication/logout", new LogoutRequest(tokens.RefreshToken)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await HttpClient.PostAsJsonAsync("api/v1/authentication/logout", new LogoutRequest("unknown")))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Logout_WithoutRefreshToken_Should_EndTheSessionOfTheAccessToken()
    {
        (HttpClient client, _, _, TokenResponse tokens) = await RegisterWithTokensAsync();

        HttpResponseMessage logout = await client.PostAsJsonAsync("api/v1/authentication/logout", new LogoutRequest(null));

        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetAsync("api/v1/users/auth")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await ShouldBeInvalidRefreshTokenAsync(await RefreshAsync(tokens.RefreshToken));
    }

    [Fact]
    public async Task RevokeSession_And_RevokeOthers_Should_SignOutOtherDevices()
    {
        (HttpClient first, _, string email, _) = await RegisterWithTokensAsync();
        TokenResponse second = await LoginWithAsync(email);
        TokenResponse third = await LoginWithAsync(email);
        (HttpClient secondClient, _) = Authenticate(second);
        (HttpClient thirdClient, _) = Authenticate(third);

        HttpResponseMessage revoked = await first.DeleteAsync($"api/v1/users/me/sessions/{SessionIdOf(second)}");

        revoked.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await secondClient.GetAsync("api/v1/users/auth")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await ShouldBeInvalidRefreshTokenAsync(await RefreshAsync(second.RefreshToken));

        // Already revoked, or someone else's session: not found.
        HttpResponseMessage again = await first.DeleteAsync($"api/v1/users/me/sessions/{SessionIdOf(second)}");
        again.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await again.GetProblemDetailsAsync()).Title.Should().Be("Session.NotFound");

        (HttpClient stranger, _) = await CreateAuthenticatedUserAsync();
        (await stranger.DeleteAsync($"api/v1/users/me/sessions/{SessionIdOf(third)}")).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
        (await thirdClient.GetAsync("api/v1/users/auth")).StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage others = await first.PostAsync("api/v1/users/me/sessions/revoke-others", null);

        others.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await thirdClient.GetAsync("api/v1/users/auth")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await first.GetAsync("api/v1/users/auth")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await first.GetFromJsonAsync<List<SessionResponse>>("api/v1/users/me/sessions"))
            .Should().ContainSingle().Which.IsCurrent.Should().BeTrue();
    }

    [Fact]
    public async Task ChangePassword_Should_SignOutOtherDevices_ButKeepTheCurrentOne()
    {
        (HttpClient first, Guid userId, string email, TokenResponse firstTokens) = await RegisterWithTokensAsync();
        TokenResponse second = await LoginWithAsync(email);
        (HttpClient secondClient, _) = Authenticate(second);

        HttpResponseMessage changed = await first.PutAsJsonAsync(
            $"api/v1/users/{userId}/change-password", new ChangePasswordRequest(Password, NewPassword));

        changed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await secondClient.GetAsync("api/v1/users/auth")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await ShouldBeInvalidRefreshTokenAsync(await RefreshAsync(second.RefreshToken));
        (await first.GetAsync("api/v1/users/auth")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await RefreshAsync(firstTokens.RefreshToken)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetPassword_Should_SignOutEveryDevice()
    {
        (HttpClient client, _, string email, TokenResponse tokens) = await RegisterWithTokensAsync();

        (await HttpClient.PostAsJsonAsync("api/v1/authentication/forgot-password", new ForgotPasswordRequest(email)))
            .StatusCode.Should().Be(HttpStatusCode.Accepted);
        PasswordResetEmail resetEmail = Factory.Emails.PasswordResetEmails(email).Should().ContainSingle().Subject;

        HttpResponseMessage reset = await HttpClient.PostAsJsonAsync(
            "api/v1/authentication/reset-password",
            new ResetPasswordRequest(RecordingEmailNotificationService.TokenFromLink(resetEmail.Link), NewPassword));

        reset.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetAsync("api/v1/users/auth")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await ShouldBeInvalidRefreshTokenAsync(await RefreshAsync(tokens.RefreshToken));
    }

    [Fact]
    public async Task Sessions_Should_RequireAuthentication()
    {
        (await HttpClient.GetAsync("api/v1/users/me/sessions")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await HttpClient.PostAsync("api/v1/users/me/sessions/revoke-others", null)).StatusCode
            .Should().Be(HttpStatusCode.Unauthorized);
    }

    private static Guid SessionIdOf(TokenResponse tokens) =>
        Guid.Parse(new JsonWebToken(tokens.Token).GetClaim("sid").Value);

    private static async Task ShouldBeInvalidRefreshTokenAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.GetProblemDetailsAsync()).Title.Should().Be("Authentication.InvalidRefreshToken");
    }

    private Task<HttpResponseMessage> RefreshAsync(string refreshToken) =>
        HttpClient.PostAsJsonAsync("api/v1/authentication/refresh-token", new RefreshTokenRequest(refreshToken));

    private async Task<TokenResponse> LoginWithAsync(string email, string? userAgent = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/authentication/login")
        {
            Content = JsonContent.Create(new LoginRequest(email, Password)),
        };

        if (userAgent is not null)
        {
            request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        }

        HttpResponseMessage response = await HttpClient.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        return await response.GetTokenAsync();
    }
}
