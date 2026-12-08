namespace TaskFlow.Notifications.Tests.Infrastructure;

/// <summary>Shares one <see cref="NotificationsFactory"/> (one PostgreSQL container) across all test classes.</summary>
[CollectionDefinition(Name)]
public sealed class NotificationsCollection : ICollectionFixture<NotificationsFactory>
{
    public const string Name = "Notifications";
}
