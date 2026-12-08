namespace TaskFlow.Application.Features.Projects;

public sealed record ProjectSummaryResponse(
    Guid Id,
    string Name,
    string? Description,
    bool IsArchived,
    int TaskCount,
    int CompletedTaskCount,
    DateTime CreatedAtUtc);

public sealed record ProjectDetailsResponse(
    Guid Id,
    string Name,
    string? Description,
    bool IsArchived,
    DateTime CreatedAtUtc,
    IReadOnlyList<TaskResponse> Tasks);

public sealed record TaskResponse(
    Guid Id,
    string Title,
    string Status,
    string Priority,
    DateTime? DueDateUtc,
    DateTime? CompletedAtUtc,
    DateTime CreatedAtUtc);
