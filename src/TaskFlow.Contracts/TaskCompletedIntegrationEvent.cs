namespace TaskFlow.Contracts;

/// <summary>
/// Published by the TaskFlow API when a task is completed.
/// </summary>
/// <remarks>
/// <para>
/// This is a PUBLIC CONTRACT between services: other processes deserialize it by its full type name
/// (<c>TaskFlow.Contracts:TaskCompletedIntegrationEvent</c>) and its property names. Evolve it only by ADDING
/// fields (consumers must tolerate their absence); never rename, remove or change the type of an existing field,
/// and never move the type to another namespace. A breaking change needs a new message type.
/// </para>
/// <para>
/// <see cref="TenantId"/> is explicit because consumers have no JWT and no tenant context: the message itself is
/// the only source of truth for which tenant the data belongs to.
/// </para>
/// </remarks>
/// <param name="EventId">
/// Unique id of this occurrence. It is also used as the transport message id, so consumers can deduplicate
/// redeliveries of the same event.
/// </param>
/// <param name="TenantId">The tenant that owns the project and task.</param>
/// <param name="ProjectId">The project containing the task.</param>
/// <param name="TaskId">The completed task.</param>
/// <param name="Title">The task title at the time it was completed.</param>
/// <param name="CompletedAtUtc">When the task was completed (UTC).</param>
public sealed record TaskCompletedIntegrationEvent(
    Guid EventId,
    Guid TenantId,
    Guid ProjectId,
    Guid TaskId,
    string Title,
    DateTime CompletedAtUtc);
