using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Projects;

public sealed record TaskCompletedDomainEvent(Guid ProjectId, Guid TaskId, string Title, DateTime OccurredOnUtc)
    : IDomainEvent;
