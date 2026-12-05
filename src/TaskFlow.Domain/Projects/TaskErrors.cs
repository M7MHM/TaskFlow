using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Projects;

public static class TaskErrors
{
    public static readonly Error AlreadyStarted =
        Error.Conflict("Task.AlreadyStarted", "The task has already been started.");

    public static readonly Error AlreadyCompleted =
        Error.Conflict("Task.AlreadyCompleted", "The task has already been completed.");

    public static readonly Error TitleEmpty =
        Error.Validation("Task.TitleEmpty", "Task title is required.");

    public static readonly Error TitleTooShort =
        Error.Validation("Task.TitleTooShort", $"Task title must be at least {TaskTitle.MinLength} characters.");

    public static readonly Error TitleTooLong =
        Error.Validation("Task.TitleTooLong", $"Task title must be at most {TaskTitle.MaxLength} characters.");
}
