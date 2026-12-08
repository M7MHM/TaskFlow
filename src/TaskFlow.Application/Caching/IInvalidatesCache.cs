namespace TaskFlow.Application.Caching;

/// <summary>
/// Marks a request whose successful execution makes cached data stale.
/// <see cref="Behaviors.CacheInvalidationBehavior{TRequest, TResponse}"/> invalidates the tags after success.
/// </summary>
/// <remarks>
/// Implementations must hide the property from the wire contract (e.g. <c>[JsonIgnore]</c>): the server decides
/// what to invalidate, never the client.
/// </remarks>
public interface IInvalidatesCache
{
    IReadOnlyCollection<string> CacheTagsToInvalidate { get; }
}
