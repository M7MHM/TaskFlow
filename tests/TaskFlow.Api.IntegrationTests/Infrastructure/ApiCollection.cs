namespace TaskFlow.Api.IntegrationTests.Infrastructure;

/// <summary>Shares one <see cref="ApiFactory"/> (and so one PostgreSQL container) across all API test classes.</summary>
[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "Api";
}
