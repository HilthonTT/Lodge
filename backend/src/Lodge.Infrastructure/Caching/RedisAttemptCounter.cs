using Lodge.Application.Abstractions.Caching;
using StackExchange.Redis;

namespace Lodge.Infrastructure.Caching;

/// <summary>
/// Counts attempts in Redis.
/// </summary>
internal sealed class RedisAttemptCounter(IConnectionMultiplexer redis) : IAttemptCounter
{
    private const string KeyPrefix = "lodge:attempts:";

    // One script, so a crash between the two commands cannot leave a counter that never expires.
    private const string IncrementScript =
        """
        local count = redis.call('INCR', KEYS[1])
        if count == 1 then
            redis.call('PEXPIRE', KEYS[1], ARGV[1])
        end
        return count
        """;

    public async Task<long> IncrementAsync(string key, TimeSpan window, CancellationToken cancellationToken = default)
    {
        RedisResult count = await redis.GetDatabase()
            .ScriptEvaluateAsync(IncrementScript, [KeyPrefix + key], [(long)window.TotalMilliseconds])
            .WaitAsync(cancellationToken);

        return (long)count;
    }

    public Task ResetAsync(string key, CancellationToken cancellationToken = default) =>
        redis.GetDatabase().KeyDeleteAsync(KeyPrefix + key).WaitAsync(cancellationToken);
}
