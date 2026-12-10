using OrderManagement.Testing.Fixtures;
using Xunit;

namespace OrderManagement.IntegrationTests.Database;

[CollectionDefinition(Name)]
public sealed class DatabaseTests : ICollectionFixture<PostgresContainerFixture>
{
    public const string Name = "Database";
}
