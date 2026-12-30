namespace TaskFlow.Contracts;

// Public contract: other services deserialize it by its full type name and property names. Only add fields; never
// rename, remove or retype one, and never move the type.
public sealed record TaskCompletedIntegrationEvent(
    Guid EventId,
    Guid TenantId,
    Guid ProjectId,
    Guid TaskId,
    string Title,
    DateTime CompletedAtUtc);
