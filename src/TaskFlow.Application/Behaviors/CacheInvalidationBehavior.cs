using MediatR;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Caching;
using TaskFlow.Domain.Common;

namespace TaskFlow.Application.Behaviors;

/// <summary>
/// Invalidates the cache tags of every successful <see cref="IInvalidatesCache"/> request.
/// Invalidation lives in this one place so no handler can forget it: a command only declares what it makes stale.
/// </summary>
internal sealed class CacheInvalidationBehavior<TRequest, TResponse>(ITenantCache cache)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (request is not IInvalidatesCache invalidatesCache)
        {
            return await next();
        }

        var response = await next();

        // Result<T> derives from Result, so this covers both. A failed result changed nothing: keep the cache.
        if (response is Result { IsSuccess: true })
        {
            foreach (var tag in invalidatesCache.CacheTagsToInvalidate)
            {
                await cache.RemoveByTagAsync(tag, cancellationToken);
            }
        }

        return response;
    }
}
