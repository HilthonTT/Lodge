using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lodge.Api.FunctionalTests.Abstractions;
using Lodge.Contracts.Users.Export;
using Lodge.Contracts.Wishlists;

namespace Lodge.Api.FunctionalTests.Users;

/// <summary>
/// <c>GET /users/me/export</c>: a JSON download with the caller's personal data.
/// </summary>
public class DataExportTests(FunctionalTestWebAppFactory factory) : HostingFunctionalTest(factory)
{
    [Fact]
    public async Task Export_Should_DownloadThePersonalDataAsJson()
    {
        (HttpClient host, _, Guid listingId) = await CreateHostWithListingAsync();
        (HttpClient guest, Guid guestId, Guid bookingId) = await BookAsGuestAsync(listingId, NextFreeDate(), 2, "Hello!");
        (await guest.PostAsJsonAsync("api/v1/wishlists", new WishlistNameRequest("Later"))).StatusCode
            .Should().Be(HttpStatusCode.Created);

        HttpResponseMessage response = await guest.GetAsync("api/v1/users/me/export");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
        response.Content.Headers.ContentDisposition.FileName.Should()
            .Be($"lodge-data-{DateTime.UtcNow:yyyy-MM-dd}.json");

        string json = await response.Content.ReadAsStringAsync();
        using (JsonDocument document = JsonDocument.Parse(json))
        {
            // camelCase like the rest of the API.
            document.RootElement.GetProperty("profile").GetProperty("email").GetString().Should().EndWith("@lodge.test");
        }

        DataExportResponse export = JsonSerializer.Deserialize<DataExportResponse>(json, JsonSerializerOptions.Web)!;

        export.Profile.Id.Should().Be(guestId);
        export.Profile.FirstName.Should().Be("First");
        export.Profile.HasPassword.Should().BeTrue();
        export.Sessions.Should().NotBeEmpty();
        export.Stays.Should().ContainSingle().Which.Should().Match<DataExportStay>(stay =>
            stay.Id == bookingId && stay.ApartmentId == listingId && stay.MessageToHost == "Hello!");
        export.Wishlists.Should().ContainSingle(wishlist => wishlist.Name == "Later");
        export.Listings.Should().BeEmpty();
        export.NotificationPreferences.Should().NotBeNull();

        // The host's export has the listing, not the guest's stay.
        DataExportResponse hostExport = (await host.GetFromJsonAsync<DataExportResponse>("api/v1/users/me/export"))!;
        hostExport.Listings.Should().ContainSingle(listing => listing.Id == listingId);
        hostExport.Stays.Should().BeEmpty();
    }

    [Fact]
    public async Task Export_Should_RequireAuthentication()
    {
        (await HttpClient.GetAsync("api/v1/users/me/export")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
