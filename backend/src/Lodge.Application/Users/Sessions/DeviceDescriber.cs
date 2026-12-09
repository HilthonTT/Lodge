namespace Lodge.Application.Users.Sessions;

/// <summary>
/// Turns a User-Agent header into a short description such as <c>Chrome on Windows</c>. It only recognises the common
/// browsers and operating systems; anything else is described as unknown.
/// </summary>
internal static class DeviceDescriber
{
    public const string UnknownDevice = "Unknown device";

    public static string Describe(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return UnknownDevice;
        }

        string? browser = DetectBrowser(userAgent);
        string? operatingSystem = DetectOperatingSystem(userAgent);

        return (browser, operatingSystem) switch
        {
            (not null, not null) => $"{browser} on {operatingSystem}",
            (not null, null) => browser,
            (null, not null) => operatingSystem,
            _ => UnknownDevice,
        };
    }

    // The order matters: Edge and Opera also claim to be Chrome, and Chrome also claims to be Safari.
    private static string? DetectBrowser(string userAgent) =>
        Contains(userAgent, "Edg/") || Contains(userAgent, "EdgA/") || Contains(userAgent, "EdgiOS/") ? "Edge"
        : Contains(userAgent, "OPR/") || Contains(userAgent, "Opera") ? "Opera"
        : Contains(userAgent, "SamsungBrowser/") ? "Samsung Internet"
        : Contains(userAgent, "Firefox/") || Contains(userAgent, "FxiOS/") ? "Firefox"
        : Contains(userAgent, "Chrome/") || Contains(userAgent, "CriOS/") ? "Chrome"
        : Contains(userAgent, "Safari/") ? "Safari"
        : null;

    private static string? DetectOperatingSystem(string userAgent) =>
        Contains(userAgent, "iPhone") || Contains(userAgent, "iPad") || Contains(userAgent, "iPod") ? "iOS"
        : Contains(userAgent, "Android") ? "Android"
        : Contains(userAgent, "Windows") ? "Windows"
        : Contains(userAgent, "Mac OS X") || Contains(userAgent, "Macintosh") ? "macOS"
        : Contains(userAgent, "CrOS") ? "ChromeOS"
        : Contains(userAgent, "Linux") ? "Linux"
        : null;

    private static bool Contains(string userAgent, string value) =>
        userAgent.Contains(value, StringComparison.OrdinalIgnoreCase);
}
