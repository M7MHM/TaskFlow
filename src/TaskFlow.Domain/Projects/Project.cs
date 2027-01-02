using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Projects;

public sealed class Project : AggregateRoot, ITenantEntity
{
    public const int DescriptionMaxLength = 1000;

    private readonly List<TaskItem> _tasks = [];

    private Project()
    {
    }

    private Project(ProjectName name, string? description, Guid createdByUserId, DateTime utcNow)
        : base(NewId(utcNow))
    {
        Name = name;
        Description = description;
        CreatedByUserId = createdByUserId;
        CreatedAtUtc = utcNow;
    }

    public ProjectName Name { get; private set; } = null!;

    public string? Description { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public bool IsArchived { get; private set; }

    /// <summary>
    /// Changes with every task change, so the project row is saved too and its concurrency token catches a parallel archive.
    /// </summary>
    public int TasksRevision { get; private set; }

    public Guid TenantId { get; private set; }
    public IReadOnlyCollection<TaskItem> Tasks => _tasks.AsReadOnly();

    public static Result<Project> Create(string name, string? description, Guid createdByUserId, DateTime utcNow)
    {
        if (createdByUserId == Guid.Empty)
        {
            throw new DomainException("A project must have a creator.");
        }

        var nameResult = ProjectName.Create(name);
        if (nameResult.IsFailure)
        {
            return nameResult.Error;
        }

        var normalizedDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (normalizedDescription?.Length > DescriptionMaxLength)
        {
            return ProjectErrors.DescriptionTooLong;
        }

        var project = new Project(nameResult.Value, normalizedDescription, createdByUserId, utcNow);
        project.Raise(new ProjectCreatedDomainEvent(project.Id, project.Name.Value, utcNow));

        return project;
    }

    public Result Rename(string newName)
    {
        if (IsArchived)
        {
            return ProjectErrors.Archived;
        }

        var nameResult = ProjectName.Create(newName);
        if (nameResult.IsFailure)
        {
            return nameResult.Error;
        }

        Name = nameResult.Value;
        return Result.Success();
    }

    public Result Archive()
    {
        if (IsArchived)
        {
            return ProjectErrors.AlreadyArchived;
        }

        IsArchived = true;
        return Result.Success();
    }

    public Result<TaskItem> AddTask(string title, TaskPriority priority, DateTime? dueDateUtc, DateTime utcNow)
    {
        if (IsArchived)
        {
            return ProjectErrors.Archived;
        }

        var titleResult = TaskTitle.Create(title);
        if (titleResult.IsFailure)
        {
            return titleResult.Error;
        }

        var task = new TaskItem(Id, titleResult.Value, priority, dueDateUtc, utcNow);

        if (TenantId != Guid.Empty)
        {
            task.SetTenant(TenantId);
        }

        _tasks.Add(task);
        TasksRevision++;

        return task;
    }

    public Result StartTask(Guid taskId)
    {
        if (IsArchived)
        {
            return ProjectErrors.Archived;
        }

        var task = FindTask(taskId);
        if (task is null)
        {
            return ProjectErrors.TaskNotFound;
        }

        var result = task.Start();
        if (result.IsFailure)
        {
            return result;
        }

        TasksRevision++;
        return Result.Success();
    }

    public Result CompleteTask(Guid taskId, DateTime utcNow)
    {
        if (IsArchived)
        {
            return ProjectErrors.Archived;
        }

        var task = FindTask(taskId);
        if (task is null)
        {
            return ProjectErrors.TaskNotFound;
        }

        var result = task.Complete(utcNow);
        if (result.IsFailure)
        {
            return result;
        }

        TasksRevision++;
        Raise(new TaskCompletedDomainEvent(Id, task.Id, task.Title.Value, utcNow));
        return Result.Success();
    }

    private TaskItem? FindTask(Guid taskId) => _tasks.FirstOrDefault(t => t.Id == taskId);

    public void SetTenant(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
            throw new DomainException("TenantId cannot be empty.");

        if (TenantId != Guid.Empty && TenantId != tenantId)
            throw new DomainException("Tenant cannot be changed once set.");

        TenantId = tenantId;
    }

}
