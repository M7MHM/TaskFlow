using TaskFlow.Domain.Common;

namespace TaskFlow.Application.Features.Projects;

public static class ProjectAccessErrors
{
    public static readonly Error ArchiveForbidden =
        Error.Forbidden("Project.ArchiveForbidden", "Only administrators can archive projects.");
}
