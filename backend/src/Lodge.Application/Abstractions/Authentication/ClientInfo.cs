namespace Lodge.Application.Abstractions.Authentication;

/// <summary>
/// Describes the client of the current request, for the list of signed-in devices. Informational only.
/// </summary>
/// <param name="UserAgent">The User-Agent header, or null.</param>
/// <param name="IpAddress">The client IP address, or null.</param>
public sealed record ClientInfo(string? UserAgent, string? IpAddress);
