using System.Net;
using OrderManagement.Contracts.Auth;
using OrderManagement.Contracts.Roles;
using OrderManagement.Contracts.Users;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Security;
using OrderManagement.Testing;
using Xunit;

namespace OrderManagement.IntegrationTests.Auth;

/// <summary>A change of access takes effect on the very next request, not when the 15-minute token runs out.</summary>
[Collection(ApiTests.Name)]
public sealed class RevocationTests(IntegrationApiFactory factory) : AuthTestBase(factory)
{
    [Fact]
    public async Task ChangingAUsersRoles_InvalidatesTheirToken_AndTheNewOneCarriesTheNewAccess()
    {
        using var superAdmin = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);
        using var before = await Factory.CreateClientAsAsync(TestUsers.Admin1);
        await before.GetApiAsync("/users").ShouldBeAsync(HttpStatusCode.OK);

        await superAdmin.PutApiAsync($"/users/{TestUsers.Admin1.Id}/roles", new SetUserRolesRequest([SystemRoles.CustomerId])).ShouldBeAsync(HttpStatusCode.OK);

        await before.GetApiAsync("/users").ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.TokenStale);
        using var after = await Factory.CreateClientAsAsync(TestUsers.Admin1);
        await after.GetApiAsync("/users").ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task ChangingARolesPermissions_InvalidatesTheTokensOfEveryHolder()
    {
        using var superAdmin = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);
        using var before = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);
        using var unaffected = await Factory.CreateClientAsAsync(TestUsers.Admin1);
        await before.GetApiAsync("/users").ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        await superAdmin.PutApiAsync($"/roles/{SystemRoles.WarehouseId}/permissions", new SetRolePermissionsRequest([Permissions.ProductsRead, Permissions.UsersRead]))
            .ShouldBeAsync(HttpStatusCode.OK);

        await before.GetApiAsync("/users").ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.TokenStale);
        using var after = await Factory.CreateClientAsAsync(TestUsers.Warehouse1);
        await after.GetApiAsync("/users").ShouldBeAsync(HttpStatusCode.OK);
        await unaffected.GetApiAsync("/users").ShouldBeAsync(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeactivatingAUser_EndsTheirAccessAndTheirSessions()
    {
        using var superAdmin = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);
        using var client = Factory.CreateAnonymousClient();
        var login = await Factory.LoginAsync(TestUsers.CustomerA, client);

        await superAdmin.PostApiAsync($"/users/{TestUsers.CustomerA.Id}/deactivate").ShouldBeAsync(HttpStatusCode.OK);

        await client.GetApiAsync("/auth/me", login.AccessToken).ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.TokenStale);
        await client.PostApiAsync("/auth/refresh", new RefreshRequest(login.RefreshToken)).ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidRefreshToken);

        await superAdmin.PostApiAsync($"/users/{TestUsers.CustomerA.Id}/activate").ShouldBeAsync(HttpStatusCode.OK);
        await client.PostApiAsync("/auth/login", new LoginRequest(TestUsers.CustomerA.Email, TestUsers.Password)).ShouldBeAsync(HttpStatusCode.OK);
    }
}
