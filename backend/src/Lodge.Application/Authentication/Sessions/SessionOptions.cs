using System.ComponentModel.DataAnnotations;

namespace Lodge.Application.Authentication.Sessions;

/// <summary>
/// Sign-in session settings (section <c>Sessions</c>).
/// </summary>
public sealed class SessionOptions
{
    public const string SectionName = "Sessions";

    /// <summary>
    /// Gets or sets how long a refresh token stays valid. Every refresh extends it, so a session expires after this
    /// many days without use.
    /// </summary>
    [Range(1, 365)]
    public int RefreshTokenLifetimeInDays { get; set; } = 30;

    internal TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(RefreshTokenLifetimeInDays);
}
