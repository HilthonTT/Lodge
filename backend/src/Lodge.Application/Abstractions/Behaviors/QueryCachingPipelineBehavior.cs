using Lodge.Application.Abstractions.Caching;
using Lodge.Domain.Core.Primitives;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Lodge.Application.Abstractions.Behaviors;

/// <summary>
/// Caches successful results of <see cref="ICachedQuery"/> requests. When the cache is unavailable, the query simply runs.
/// </summary>
/// <remarks>
/// The cache is consulted <em>before</em> the handler runs, so only queries whose result does not depend on
/// the caller (public data) may implement <see cref="ICachedQuery"/>; otherwise authorization checks in the
/// handler would be bypassed on a cache hit.
/// </remarks>
internal sealed partial class QueryCachingPipelineBehavior<TRequest, TResponse>(
    ICacheService cacheService,
    ILogger<QueryCachingPipelineBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : ICachedQuery
    where TResponse : Result
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        string requestName = typeof(TRequest).Name;

        TResponse? cachedResult = await GetCachedAsync(request.CacheKey, cancellationToken);

        if (cachedResult is not null)
        {
            LogCacheHit(logger, requestName);
            return cachedResult;
        }

        LogCacheMiss(logger, requestName);

        TResponse result = await next(cancellationToken);

        if (result.IsSuccess)
        {
            await CacheAsync(request, result, cancellationToken);
        }

        return result;
    }

    private async Task<TResponse?> GetCachedAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            return await cacheService.GetAsync<TResponse>(key, cancellationToken);
        }
#pragma warning disable CA1031 // The cache is an optimisation, not a dependency.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogCacheUnavailable(logger, exception, key);
            return null;
        }
    }

    private async Task CacheAsync(TRequest request, TResponse result, CancellationToken cancellationToken)
    {
        try
        {
            await cacheService.SetAsync(request.CacheKey, result, request.Expiration, cancellationToken);
        }
#pragma warning disable CA1031 // The cache is an optimisation, not a dependency.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogCacheUnavailable(logger, exception, request.CacheKey);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The cache is unavailable for {CacheKey}")]
    private static partial void LogCacheUnavailable(ILogger logger, Exception exception, string cacheKey);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Cache hit for {RequestName}")]
    private static partial void LogCacheHit(ILogger logger, string requestName);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Cache miss for {RequestName}")]
    private static partial void LogCacheMiss(ILogger logger, string requestName);
}
