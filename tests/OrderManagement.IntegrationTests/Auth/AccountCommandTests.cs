using System.Net;
using Microsoft.Extensions.Configuration;
using OrderManagement.Api.Cli;
using OrderManagement.Contracts.Auth;
using OrderManagement.Identity.Infrastructure.Seeding;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.SharedKernel;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Auth;

/// <summary>The commands that create the first accounts: <c>create-superadmin</c> and <c>seed-demo-users</c>.</summary>
[Collection(ApiTests.Name)]
public sealed class AccountCommandTests(IntegrationApiFactory factory) : ApiTestBase(factory)
{
    private const string FirstPassword = "First-Passw0rd!";
    private const string OtherPassword = "Other-Passw0rd!";

    [Fact]
    public async Task CreateSuperAdmin_CreatesAnAccountThatCanSignIn_AndIsSafeToRepeat()
    {
        string[] command = ["create-superadmin", "--email", "owner@example.com"];

        (await RunAsync(command, ("Seed:SuperAdminPassword", FirstPassword))).ShouldBe(0);
        (await RunAsync(command, ("Seed:SuperAdminPassword", OtherPassword))).ShouldBe(0);

        // The second run found the account and left its password alone.
        (await Factory.Database.ScalarAsync<long>("SELECT count(*) FROM oms.users WHERE email = 'owner@example.com'", Ct)).ShouldBe(1);
        using var client = Factory.CreateAnonymousClient();
        using var login = await client.PostApiAsync("/auth/login", new LoginRequest("owner@example.com", FirstPassword));
        var tokens = await login.ReadAsync<AuthResponse>();
        using var me = await client.GetApiAsync("/users", tokens.AccessToken);
        me.StatusCode.ShouldBe(HttpStatusCode.OK);
        await client.PostApiAsync("/auth/login", new LoginRequest("owner@example.com", OtherPassword))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
    }

    [Theory]
    [InlineData("create-superadmin", null, FirstPassword)]
    [InlineData("create-superadmin", "owner@example.com", null)]
    [InlineData("create-superadmin", "owner@example.com", "short")]
    [InlineData("seed-demo-users", null, null)]
    public async Task MissingEmailOrPassword_FailsWithoutCreatingAnything(string name, string? email, string? password)
    {
        var before = await Factory.Database.ScalarAsync<long>("SELECT count(*) FROM oms.users", Ct);
        string[] command = email is null ? [name] : [name, "--email", email];

        var exitCode = await RunAsync(command, ("Seed:SuperAdminPassword", password), ("Seed:DemoPassword", null));

        exitCode.ShouldBe(1);
        (await Factory.Database.ScalarAsync<long>("SELECT count(*) FROM oms.users", Ct)).ShouldBe(before);
        AllLoggedText().ShouldNotContain(FirstPassword);
    }

    [Fact]
    public async Task SeedDemoUsers_CreatesEveryDemoAccount_AndOnlyResetsPasswordsWhenAsked()
    {
        var account = DemoAccounts.All[0];
        using var client = Factory.CreateAnonymousClient();

        (await RunAsync(["seed-demo-users"], ("Seed:DemoPassword", FirstPassword))).ShouldBe(0);
        (await RunAsync(["seed-demo-users"], ("Seed:DemoPassword", OtherPassword))).ShouldBe(0);
        await client.PostApiAsync("/auth/login", new LoginRequest(account.Email, FirstPassword)).ShouldBeAsync(HttpStatusCode.OK);

        (await RunAsync(["seed-demo-users", "--reset-password"], ("Seed:DemoPassword", OtherPassword))).ShouldBe(0);
        await client.PostApiAsync("/auth/login", new LoginRequest(account.Email, OtherPassword)).ShouldBeAsync(HttpStatusCode.OK);

        var emails = string.Join(",", DemoAccounts.All.Select(a => $"'{a.Email}'"));
        (await Factory.Database.ScalarAsync<long>($"SELECT count(*) FROM oms.users u JOIN oms.user_roles r ON r.user_id = u.id WHERE u.email IN ({emails})", Ct))
            .ShouldBe(DemoAccounts.All.Count);
    }

    [Fact]
    public async Task SyncPermissions_Succeeds_AndOtherArgumentsAreNotCommands()
    {
        (await RunAsync(["sync-permissions"])).ShouldBe(0);

        AccountCommands.IsCommand(["sync-permissions"]).ShouldBeTrue();
        AccountCommands.IsCommand([]).ShouldBeFalse();
        AccountCommands.IsCommand(["--urls", "http://localhost:5080"]).ShouldBeFalse();
    }

    private Task<int> RunAsync(string[] command, params (string Key, string? Value)[] settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings.Select(s => KeyValuePair.Create(s.Key, s.Value))).Build();
        return AccountCommands.RunAsync(Factory.Services, configuration, command);
    }
}
