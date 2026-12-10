using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Testing.Fixtures;

namespace OrderManagement.IntegrationTests.Api;

/// <summary>The application plus test-only routes that throw on demand, so error handling is exercised end to end.</summary>
public sealed class IntegrationApiFactory : ApiFactory
{
    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddSingleton<IStartupFilter, ThrowingStartupFilter>();
}
