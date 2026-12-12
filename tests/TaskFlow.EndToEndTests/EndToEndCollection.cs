namespace TaskFlow.EndToEndTests;

/// <summary>Shares one <see cref="EndToEndFixture"/> (one PostgreSQL + one RabbitMQ container) across all test classes.</summary>
[CollectionDefinition(Name)]
public sealed class EndToEndCollection : ICollectionFixture<EndToEndFixture>
{
    public const string Name = "EndToEnd";
}
