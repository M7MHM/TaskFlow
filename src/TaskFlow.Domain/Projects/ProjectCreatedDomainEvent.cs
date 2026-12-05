using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Projects;

public sealed record ProjectCreatedDomainEvent(Guid ProjectId, string Name, DateTime OccurredOnUtc) : IDomainEvent;
