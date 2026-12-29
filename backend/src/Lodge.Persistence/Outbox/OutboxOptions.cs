using System.ComponentModel.DataAnnotations;

namespace Lodge.Persistence.Outbox;

/// <summary>
/// Outbox processing settings (section <c>BackgroundJobs:Outbox</c>).
/// </summary>
public sealed class OutboxOptions
{
    public const string SectionName = "BackgroundJobs:Outbox";

    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromHours(1);

    /// <summary>
    /// Hangfire cron expression (6 fields = with seconds). Defaults to every 10 seconds.
    /// </summary>
    [Required]
    public string Schedule { get; set; } = "0/10 * * * * *";

    [Range(1, 1000)]
    public int BatchSize { get; set; } = 20;

    /// <summary>
    /// How often a failing message is tried before it is given up on. The delay doubles after every failure (10 s,
    /// 20 s, 40 s, ... up to an hour), so the default rides out an outage of about seven hours.
    /// </summary>
    [Range(1, 100)]
    public int MaxAttempts { get; set; } = 15;

    /// <summary>
    /// Gets the delay before the next attempt.
    /// </summary>
    /// <param name="failedAttempts">The number of failed attempts, including the last one.</param>
    public static TimeSpan RetryDelay(int failedAttempts)
    {
        // The exponent is capped so the shift cannot overflow; the delay is capped long before that.
        double seconds = 10d * (1L << Math.Clamp(failedAttempts - 1, 0, 30));

        return seconds >= MaxRetryDelay.TotalSeconds ? MaxRetryDelay : TimeSpan.FromSeconds(seconds);
    }
}
