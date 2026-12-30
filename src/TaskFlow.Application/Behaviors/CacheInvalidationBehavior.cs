using MediatR;
using Microsoft.Extensions.Logging;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Caching;
using TaskFlow.Domain.Common;

namespace TaskFlow.Application.Behaviors;

internal sealed class CacheInvalidationBehavior<TRequest, TResponse>(
    ITenantCache cache,
    ILogger<CacheInvalidationBehavior<TRequest, TResponse>> logger)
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

        if (response is Result { IsSuccess: true })
        {
            foreach (var tag in invalidatesCache.CacheTagsToInvalidate)
            {
                await InvalidateAsync(tag);
            }
        }

        return response;
    }

    private async Task InvalidateAsync(string tag)
    {
        try
        {
            await cache.RemoveByTagAsync(tag, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Cache tag {CacheTag} could not be invalidated after {RequestType} was committed",
                tag,
                typeof(TRequest).Name);
        }
    }
}
