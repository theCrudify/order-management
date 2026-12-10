using Xunit;

namespace OrderManagement.IntegrationTests.Api;

[CollectionDefinition(Name)]
public sealed class ApiTests : ICollectionFixture<IntegrationApiFactory>
{
    public const string Name = "Api";
}
