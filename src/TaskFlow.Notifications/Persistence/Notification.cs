using TaskFlow.Contracts;

namespace TaskFlow.Notifications.Persistence;

public sealed class Notification
{
    public const int MessageMaxLength = 500;

    private Notification()
    {
    }

    public Guid Id { get; private set; }

    public Guid EventId { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid ProjectId { get; private set; }

    public Guid TaskId { get; private set; }

    public string Message { get; private set; } = string.Empty;

    public DateTime CreatedAtUtc { get; private set; }

    public static Notification ForCompletedTask(TaskCompletedIntegrationEvent integrationEvent, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        return new Notification
        {
            Id = Guid.CreateVersion7(),
            EventId = integrationEvent.EventId,
            TenantId = integrationEvent.TenantId,
            ProjectId = integrationEvent.ProjectId,
            TaskId = integrationEvent.TaskId,
            Message = TaskCompletedMessage(integrationEvent.Title),
            CreatedAtUtc = utcNow,
        };
    }

    private static string TaskCompletedMessage(string title)
    {
        const string prefix = "Task '";
        const string suffix = "' was completed.";

        var maxTitleLength = MessageMaxLength - prefix.Length - suffix.Length;
        if (title.Length > maxTitleLength)
        {
            title = title[..(maxTitleLength - 1)] + "…";
        }

        return prefix + title + suffix;
    }
}
