namespace Lodge.Application.Abstractions.Caching;

/// <summary>
/// Counts attempts within a time window, shared by every API instance.
/// </summary>
public interface IAttemptCounter
{
    /// <summary>
    /// Counts an attempt and returns the total, including this one. Atomic: parallel callers all get different totals.
    /// </summary>
    /// <param name="key">What is counted.</param>
    /// <param name="window">How long the attempts are remembered, from the first one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<long> IncrementAsync(string key, TimeSpan window, CancellationToken cancellationToken = default);

    /// <summary>
    /// Forgets the attempts.
    /// </summary>
    Task ResetAsync(string key, CancellationToken cancellationToken = default);
}
