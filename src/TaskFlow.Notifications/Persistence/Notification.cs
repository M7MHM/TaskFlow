using TaskFlow.Contracts;

namespace TaskFlow.Notifications.Persistence;

/// <summary>A notification shown to the users of one tenant.</summary>
public sealed class Notification
{
    public const int MessageMaxLength = 500;

    private Notification()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>The integration event this notification was created from. Unique: one notification per event.</summary>
    public Guid EventId { get; private set; }

    /// <summary>Owner tenant, taken from the event (this service has no tenant context of its own when consuming).</summary>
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

        // The producer currently caps titles well below this, but the contract does not promise it: never fail on length.
        var maxTitleLength = MessageMaxLength - prefix.Length - suffix.Length;
        if (title.Length > maxTitleLength)
        {
            title = title[..(maxTitleLength - 1)] + "…";
        }

        return prefix + title + suffix;
    }
}
