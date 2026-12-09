using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Lodge.Api.FunctionalTests.Abstractions;
using Lodge.Api.FunctionalTests.Extensions;
using Lodge.Contracts.Authentication;
using Lodge.Contracts.Common;
using Lodge.Contracts.Emails;
using Lodge.Contracts.Users;
using Lodge.Contracts.Wishlists;
using Lodge.Domain.Users;
using Lodge.Infrastructure.Cryptography;
using Lodge.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lodge.Api.FunctionalTests.Users;

/// <summary>
/// <c>DELETE /users/me</c>: confirmation, the conditions that block a deletion, and the anonymization.
/// </summary>
public class AccountDeletionTests(FunctionalTestWebAppFactory factory) : HostingFunctionalTest(factory)
{
    [Fact]
    public async Task Delete_Should_AnonymizeTheAccount_AndSignItOutEverywhere()
    {
        (HttpClient client, Guid userId, string email, TokenResponse tokens) = await RegisterWithTokensAsync();
        string avatarUrl = await UploadAvatarAsync(client, userId);
        (await client.PostAsJsonAsync("api/v1/wishlists", new WishlistNameRequest("Someday"))).StatusCode
            .Should().Be(HttpStatusCode.Created);

        HttpResponseMessage wrongPassword = await DeleteAccountAsync(client, new DeleteAccountRequest("wrong", null, null));
        await ShouldFailWithAsync(wrongPassword, HttpStatusCode.BadRequest, "User.InvalidCurrentPassword");

        HttpResponseMessage deleted = await DeleteAccountAsync(client, new DeleteAccountRequest(Password, null, null));

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Confirmed to the original address before it was anonymized.
        Factory.Emails.Sent<AccountDeletedEmail>().Should().ContainSingle(sent => sent.EmailTo == email)
            .Which.Name.Should().Be("First Last");

        // Signed out everywhere and unable to sign in again.
        (await client.GetAsync("api/v1/users/auth")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await HttpClient.PostAsJsonAsync("api/v1/authentication/refresh-token", new RefreshTokenRequest(tokens.RefreshToken)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        HttpResponseMessage login = await HttpClient.PostAsJsonAsync("api/v1/authentication/login", new LoginRequest(email, Password));
        await ShouldFailWithAsync(login, HttpStatusCode.BadRequest, "Authentication.InvalidEmailOrPassword");

        // The public profile is gone and the avatar is deleted.
        (await HttpClient.GetAsync($"api/v1/users/{userId}/profile")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        Factory.Blobs.Contains(Guid.Parse(avatarUrl[^36..])).Should().BeFalse();

        await using (AsyncServiceScope scope = Factory.Services.CreateAsyncScope())
        {
            LodgeDbContext dbContext = scope.ServiceProvider.GetRequiredService<LodgeDbContext>();

            User user = await dbContext.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == userId);
            user.Deleted.Should().BeTrue();
            user.DeletedOnUtc.Should().NotBeNull();
            user.FullName.Should().Be(User.DeletedDisplayName);
            user.Email.Value.Should().Be(User.DeletedEmail(userId));
            user.HasPassword.Should().BeFalse();
            user.ImageId.Should().BeNull();

            (await dbContext.Wishlists.AnyAsync(w => w.UserId == userId)).Should().BeFalse();
            (await dbContext.UserSessions.AnyAsync(s => s.UserId == userId && s.RevokedOnUtc == null)).Should().BeFalse();
        }

        // The address is free again.
        (await HttpClient.PostAsJsonAsync("api/v1/authentication/register", new RegisterRequest("New", "Owner", email, Password)))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Delete_Should_BeRefused_WhileTheGuestHasAnUpcomingStay()
    {
        (HttpClient guest, Guid guestId) = await CreateAuthenticatedUserAsync();
        HttpResponseMessage booking = await PostBookingAsync(guest, guestId, await GetInstantBookApartmentIdAsync(), NextFreeDate(), 2);
        booking.StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage response = await DeleteAccountAsync(guest, new DeleteAccountRequest(Password, null, null));

        await ShouldFailWithAsync(response, HttpStatusCode.Conflict, "Account.HasUpcomingStays");
        (await guest.GetAsync("api/v1/users/auth")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Delete_Should_BeRefused_ForHostsWithUpcomingStaysOrUnpaidPayouts_AndThenDeleteTheirListings()
    {
        (HttpClient host, _, Guid listingId) = await CreateHostWithListingAsync();
        DateOnly start = NextFreeDate();
        (HttpClient guest, Guid guestId, Guid bookingId) = await BookAsGuestAsync(listingId, start, 2);

        await ShouldFailWithAsync(
            await DeleteAccountAsync(host, new DeleteAccountRequest(Password, null, null)),
            HttpStatusCode.Conflict,
            "Account.HasUpcomingHostedStays");

        // Paid and over, but the host has not been paid out yet.
        await PayAsync(guest, guestId, bookingId);
        DateOnly pastStart = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-10);
        DateOnly pastEnd = pastStart.AddDays(2);
        await ExecuteSqlAsync($"""
            UPDATE bookings SET duration_start = {pastStart}, duration_end = {pastEnd}, status = 5
            WHERE id = {bookingId}
            """);

        await ShouldFailWithAsync(
            await DeleteAccountAsync(host, new DeleteAccountRequest(Password, null, null)),
            HttpStatusCode.Conflict,
            "Account.HasPendingPayouts");

        await ExecuteSqlAsync($"UPDATE payouts SET status = 'Paid', paid_on_utc = now() WHERE booking_id = {bookingId}");

        (await DeleteAccountAsync(host, new DeleteAccountRequest(Password, null, null))).StatusCode
            .Should().Be(HttpStatusCode.NoContent);

        // The listing is gone, the guest's booking is kept.
        (await HttpClient.GetAsync($"api/v1/apartments/{listingId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await guest.GetAsync($"api/v1/bookings/{bookingId}")).StatusCode.Should().Be(HttpStatusCode.OK);

        // With the stay over, the guest can go too.
        (await DeleteAccountAsync(guest, new DeleteAccountRequest(Password, null, null))).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Delete_Should_RequireATwoFactorCode_WhenTwoFactorIsEnabled()
    {
        (HttpClient client, Guid userId) = await CreateAuthenticatedUserAsync();
        long step = TotpProvider.GetTimeStep(DateTime.UtcNow);

        HttpResponseMessage setup = await client.PostAsync($"api/v1/users/{userId}/two-factor/setup", null);
        string secret = (await setup.Content.ReadFromJsonAsync<TwoFactorSetupResponse>())!.Secret;
        (await client.PostAsJsonAsync($"api/v1/users/{userId}/two-factor/enable", new TwoFactorCodeRequest(Code(secret, step))))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        await ShouldFailWithAsync(
            await DeleteAccountAsync(client, new DeleteAccountRequest(Password, null, null)),
            HttpStatusCode.BadRequest,
            "TwoFactor.InvalidCode");

        // A code of the next step (accepted with ±1 step of drift) has not been used yet.
        (await DeleteAccountAsync(client, new DeleteAccountRequest(Password, Code(secret, step + 1), null))).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Delete_Should_RequireTheEmailAddress_ForAccountsWithoutAPassword()
    {
        (HttpClient client, Guid userId, string email) = await RegisterAsync();
        await ExecuteSqlAsync($"UPDATE users SET password_hash = NULL WHERE id = {userId}");

        await ShouldFailWithAsync(
            await DeleteAccountAsync(client, new DeleteAccountRequest(null, null, "delete")),
            HttpStatusCode.BadRequest,
            "Account.ConfirmationMismatch");

        (await DeleteAccountAsync(client, new DeleteAccountRequest(null, null, email.ToUpperInvariant()))).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Delete_Should_RequireAuthentication()
    {
        (await DeleteAccountAsync(HttpClient, new DeleteAccountRequest(Password, null, null))).StatusCode
            .Should().Be(HttpStatusCode.Unauthorized);
    }

    private static Task<HttpResponseMessage> DeleteAccountAsync(HttpClient client, DeleteAccountRequest request) =>
        client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "api/v1/users/me")
        {
            Content = JsonContent.Create(request),
        });

    private static async Task<string> UploadAvatarAsync(HttpClient client, Guid userId)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(PngBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(file, "file", "avatar.png");

        HttpResponseMessage response = await client.PostAsync($"api/v1/users/{userId}/avatar", content);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        return (await response.Content.ReadFromJsonAsync<AvatarResponse>())!.AvatarUrl;
    }

    private static string Code(string secret, long step)
    {
        Base32.TryDecode(secret, out byte[] key).Should().BeTrue();

        return TotpProvider.ComputeCode(key, step, 6);
    }
}
