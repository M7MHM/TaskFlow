using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Api.Extensions;
using TaskFlow.Application.Common;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Domain.Users;

namespace TaskFlow.Api.Controllers;

[ApiController]
[Route("api/projects")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class ProjectsController(ISender sender) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResponse<ProjectSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetAll(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = GetProjectsQuery.DefaultPageSize,
        [FromQuery] bool includeArchived = false,
        CancellationToken cancellationToken = default)
    {
        var result = await sender.Send(new GetProjectsQuery(page, pageSize, includeArchived), cancellationToken);
        return result.ToActionResult();
    }

    [HttpGet("{projectId:guid}")]
    [ProducesResponseType<ProjectDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid projectId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetProjectByIdQuery(projectId), cancellationToken);
        return result.ToActionResult();
    }

    [HttpPost]
    [ProducesResponseType<IdResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(CreateProjectCommand command, CancellationToken cancellationToken)
    {
        var result = await sender.Send(command, cancellationToken);
        if (result.IsFailure)
        {
            return result.ToProblem();
        }

        return CreatedAtAction(nameof(GetById), new { projectId = result.Value }, new IdResponse(result.Value));
    }

    [HttpPut("{projectId:guid}/name")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Rename(
        Guid projectId,
        RenameProjectCommand command,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(command with { ProjectId = projectId }, cancellationToken);
        return result.ToActionResult();
    }

    [HttpPost("{projectId:guid}/archive")]
    [Authorize(Roles = nameof(UserRole.Admin))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Archive(Guid projectId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ArchiveProjectCommand(projectId), cancellationToken);
        return result.ToActionResult();
    }

    [HttpPost("{projectId:guid}/tasks")]
    [ProducesResponseType<IdResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AddTask(
        Guid projectId,
        AddTaskCommand command,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(command with { ProjectId = projectId }, cancellationToken);
        if (result.IsFailure)
        {
            return result.ToProblem();
        }

        return CreatedAtAction(nameof(GetById), new { projectId }, new IdResponse(result.Value));
    }

    [HttpPost("{projectId:guid}/tasks/{taskId:guid}/start")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> StartTask(Guid projectId, Guid taskId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new StartTaskCommand(projectId, taskId), cancellationToken);
        return result.ToActionResult();
    }

    [HttpPost("{projectId:guid}/tasks/{taskId:guid}/complete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CompleteTask(Guid projectId, Guid taskId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new CompleteTaskCommand(projectId, taskId), cancellationToken);
        return result.ToActionResult();
    }
}
