using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Projects;

public sealed class TaskItem : Entity, ITenantEntity
{
    private TaskItem()
    {
    }

    internal TaskItem(Guid projectId, TaskTitle title, TaskPriority priority, DateTime? dueDateUtc, DateTime utcNow)
        : base(NewId(utcNow))
    {
        ProjectId = projectId;
        Title = title;
        Status = TaskItemStatus.Todo;
        Priority = priority;
        DueDateUtc = dueDateUtc;
        CreatedAtUtc = utcNow;
    }

    public Guid ProjectId { get; private set; }

    public TaskTitle Title { get; private set; } = null!;

    public TaskItemStatus Status { get; private set; }

    public TaskPriority Priority { get; private set; }

    public DateTime? DueDateUtc { get; private set; }

    public DateTime? CompletedAtUtc { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public Guid TenantId { get; private set; }


    internal Result Start()
    {
        if (Status == TaskItemStatus.Done)
        {
            return TaskErrors.AlreadyCompleted;
        }

        if (Status == TaskItemStatus.InProgress)
        {
            return TaskErrors.AlreadyStarted;
        }

        Status = TaskItemStatus.InProgress;
        return Result.Success();
    }

    // Todo -> Done directly is allowed on purpose: small tasks are often finished without ever being "started", and
    // forcing a Start first would add a request without protecting any invariant. Only Done -> Done is rejected.
    internal Result Complete(DateTime utcNow)
    {
        if (Status == TaskItemStatus.Done)
        {
            return TaskErrors.AlreadyCompleted;
        }

        Status = TaskItemStatus.Done;
        CompletedAtUtc = utcNow;
        return Result.Success();
    }

    public void SetTenant(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
            throw new DomainException("TenantId cannot be empty.");

        if (TenantId != Guid.Empty && TenantId != tenantId)
            throw new DomainException("Tenant cannot be changed once set.");

        TenantId = tenantId;
    }

}
