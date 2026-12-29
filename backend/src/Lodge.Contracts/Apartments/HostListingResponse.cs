namespace Lodge.Contracts.Apartments;

/// <summary>
/// A listing as its host sees it: the public fields plus the private and management ones.
/// </summary>
public sealed class HostListingResponse : ApartmentResponse
{
    public string? CheckInInstructions { get; set; }

    public bool IsListed { get; set; }

    public DateTime CreatedOnUtc { get; set; }

    public DateTime? ModifiedOnUtc { get; set; }
}
