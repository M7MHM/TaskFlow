namespace TaskFlow.Application.Common;

/// <summary>One page of <typeparamref name="T"/> plus what a client needs to request the others.</summary>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
