using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskFlow.Notifications.Persistence;
using TaskFlow.Notifications.Security;

namespace TaskFlow.Notifications.Endpoints;

public sealed record NotificationResponse(
    Guid Id,
    Guid ProjectId,
    Guid TaskId,
    string Message,
    DateTime CreatedAtUtc);

public sealed class NotificationsOptions
{
    public const string SectionName = "Notifications";

    [Range(1, 1000)]
    public int MaxResults { get; set; } = 100;
}

public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/notifications", GetNotificationsAsync)
            .RequireAuthorization()
            .AddEndpointFilter<ActiveTenantFilter>();

        return endpoints;
    }

    private static async Task<IResult> GetNotificationsAsync(
        ClaimsPrincipal user,
        NotificationsDbContext dbContext,
        IOptions<NotificationsOptions> options,
        CancellationToken cancellationToken)
    {
        var claim = user.FindFirst(AuthenticationExtensions.TenantIdClaim)?.Value;

        if (!Guid.TryParse(claim, out var tenantId) || tenantId == Guid.Empty)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Token has no valid tenant.");
        }

        var notifications = await dbContext.Notifications
            .AsNoTracking()
            .Where(n => n.TenantId == tenantId)
            .OrderByDescending(n => n.CreatedAtUtc)
            .ThenByDescending(n => n.Id)
            .Take(options.Value.MaxResults)
            .Select(n => new NotificationResponse(n.Id, n.ProjectId, n.TaskId, n.Message, n.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return Results.Ok(notifications);
    }
}
