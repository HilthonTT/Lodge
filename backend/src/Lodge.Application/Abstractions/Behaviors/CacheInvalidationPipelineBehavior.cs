using Lodge.Application.Abstractions.Caching;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Domain.Core.Primitives;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Lodge.Application.Abstractions.Behaviors;

/// <summary>
/// Removes the cache keys registered through <see cref="ICacheInvalidator"/> once a command has succeeded.
/// Registered outside <see cref="UnitOfWorkPipelineBehavior{TRequest,TResponse}"/>, so it runs after the commit.
/// </summary>
internal sealed partial class CacheInvalidationPipelineBehavior<TRequest, TResponse>(
    CacheInvalidator cacheInvalidator,
    ICacheService cacheService,
    ILogger<CacheInvalidationPipelineBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IBaseCommand
    where TResponse : Result
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        TResponse response = await next(cancellationToken);

        IReadOnlyList<string> keys = cacheInvalidator.Drain();

        if (response.IsSuccess)
        {
            foreach (string key in keys)
            {
                await RemoveAsync(key);
            }
        }

        return response;
    }

    /// <summary>
    /// The command is already committed: neither a cache failure nor a client that disconnected may turn it into an
    /// error or leave the outdated entry behind.
    /// </summary>
    private async Task RemoveAsync(string key)
    {
        try
        {
            await cacheService.RemoveAsync(key, CancellationToken.None);
        }
#pragma warning disable CA1031 // The entry expires on its own; see above.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogInvalidationFailed(logger, exception, key);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not remove {CacheKey} from the cache; it stays until it expires")]
    private static partial void LogInvalidationFailed(ILogger logger, Exception exception, string cacheKey);
}
