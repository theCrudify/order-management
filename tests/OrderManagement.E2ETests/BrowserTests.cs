using Xunit;

namespace OrderManagement.E2ETests;

[CollectionDefinition(Name)]
public sealed class BrowserTests : ICollectionFixture<E2EApp>
{
    public const string Name = "E2E";
}
