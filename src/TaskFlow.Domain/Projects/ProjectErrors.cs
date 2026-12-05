using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Projects;

public static class ProjectErrors
{
    public static readonly Error NotFound =
        Error.NotFound("Project.NotFound", "The project was not found.");

    public static readonly Error TaskNotFound =
        Error.NotFound("Project.TaskNotFound", "The task was not found in this project.");

    public static readonly Error Archived =
        Error.Conflict("Project.Archived", "The project is archived and cannot be modified.");

    public static readonly Error AlreadyArchived =
        Error.Conflict("Project.AlreadyArchived", "The project is already archived.");

    public static readonly Error NameEmpty =
        Error.Validation("Project.NameEmpty", "Project name is required.");

    public static readonly Error NameTooShort =
        Error.Validation("Project.NameTooShort", $"Project name must be at least {ProjectName.MinLength} characters.");

    public static readonly Error NameTooLong =
        Error.Validation("Project.NameTooLong", $"Project name must be at most {ProjectName.MaxLength} characters.");

    public static readonly Error DescriptionTooLong =
        Error.Validation(
            "Project.DescriptionTooLong",
            $"Project description must be at most {Project.DescriptionMaxLength} characters.");
}
