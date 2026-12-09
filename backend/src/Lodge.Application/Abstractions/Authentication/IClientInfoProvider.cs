namespace Lodge.Application.Abstractions.Authentication;

/// <summary>
/// Provides information about the client of the current HTTP request.
/// </summary>
public interface IClientInfoProvider
{
    /// <summary>
    /// Gets the client of the current request (both values are null outside of an HTTP request).
    /// </summary>
    ClientInfo GetClientInfo();
}
