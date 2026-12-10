using System.Net;
using OrderManagement.Contracts.Auth;
using OrderManagement.Contracts.Roles;
using OrderManagement.Contracts.Users;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Security;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Auth;

[Collection(ApiTests.Name)]
public sealed class RbacTests(IntegrationApiFactory factory) : AuthTestBase(factory)
{
    [Fact]
    public async Task CustomRoleWithOnePermission_OpensOnlyThatEndpoint()
    {
        using var admin = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);
        var auditor = await CreateRoleAsync(admin, "Auditor", Permissions.RolesRead);
        await admin.PutApiAsync($"/users/{TestUsers.NoRoleUser.Id}/roles", new SetUserRolesRequest([auditor.Id])).ShouldBeAsync(HttpStatusCode.OK);

        using var client = await Factory.CreateClientAsAsync(TestUsers.NoRoleUser);

        await client.GetApiAsync("/roles").ShouldBeAsync(HttpStatusCode.OK);
        var forbidden = await client.GetApiAsync("/users").ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        forbidden.GetProperty("meta").GetProperty("requiredPermission").GetString().ShouldBe(Permissions.UsersRead);
        AllLoggedText().ShouldContain("AccessDenied");
    }

    [Fact]
    public async Task UserWithSeveralRoles_GetsTheUnionOfTheirPermissions()
    {
        using var admin = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);
        var auditor = await CreateRoleAsync(admin, "Auditor", Permissions.RolesRead);
        await admin.PutApiAsync($"/users/{TestUsers.NoRoleUser.Id}/roles", new SetUserRolesRequest([auditor.Id, SystemRoles.CustomerId])).ShouldBeAsync(HttpStatusCode.OK);

        using var client = await Factory.CreateClientAsAsync(TestUsers.NoRoleUser);
        using var response = await client.GetApiAsync("/auth/me");
        var me = await response.ReadAsync<CurrentUserResponse>();

        me.Roles.ShouldBe(["Auditor", SystemRoles.Customer]);
        me.Permissions.ShouldContain(Permissions.RolesRead);
        me.Permissions.ShouldContain(Permissions.OrdersCreate);
        me.Permissions.ShouldBeUnique();
    }

    [Fact]
    public async Task NobodyCanGrantMoreThanTheyHoldThemselves()
    {
        using var admin = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);
        var userManager = await CreateRoleAsync(admin, "UserManager", Permissions.UsersRead, Permissions.UsersManage);
        await admin.PutApiAsync($"/users/{TestUsers.NoRoleUser.Id}/roles", new SetUserRolesRequest([userManager.Id])).ShouldBeAsync(HttpStatusCode.OK);
        using var manager = await Factory.CreateClientAsAsync(TestUsers.NoRoleUser);

        await manager.PutApiAsync($"/users/{TestUsers.NoRoleUser.Id}/roles", new SetUserRolesRequest([SystemRoles.SuperAdminId]))
            .ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await manager.PostApiAsync("/users", new CreateUserRequest("boss@example.com", "Boss", [SystemRoles.SuperAdminId]))
            .ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await manager.PutApiAsync($"/users/{TestUsers.CustomerB.Id}/roles", new SetUserRolesRequest([userManager.Id])).ShouldBeAsync(HttpStatusCode.OK);

        // The same rule guards role editing: an Admin-like role cannot be widened by someone without those permissions.
        var roleEditor = await CreateRoleAsync(admin, "RoleEditor", Permissions.RolesRead, Permissions.RolesManage);
        await admin.PutApiAsync($"/users/{TestUsers.CustomerA.Id}/roles", new SetUserRolesRequest([roleEditor.Id])).ShouldBeAsync(HttpStatusCode.OK);
        using var editor = await Factory.CreateClientAsAsync(TestUsers.CustomerA);
        await editor.PutApiAsync($"/roles/{roleEditor.Id}/permissions", new SetRolePermissionsRequest([Permissions.RolesRead, Permissions.RolesManage, Permissions.UsersManage]))
            .ShouldBeProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task BuiltInRoles_CannotBeRenamedOrDeleted()
    {
        using var admin = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);

        await admin.DeleteApiAsync($"/roles/{SystemRoles.AdminId}").ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.SystemRole);
        await admin.PutApiAsync($"/roles/{SystemRoles.AdminId}", new UpdateRoleRequest("Boss", null)).ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.SystemRole);
    }

    [Fact]
    public async Task CustomRole_CanBeRenamed_ButNotDeletedWhileAssigned()
    {
        using var admin = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);
        var auditor = await CreateRoleAsync(admin, "Auditor", Permissions.RolesRead);
        await admin.PostApiAsync("/roles", new CreateRoleRequest("Auditor", null)).ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.DuplicateResource);
        await admin.PostApiAsync("/roles", new CreateRoleRequest("Broken", null, ["no.such.permission"])).ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        await admin.PutApiAsync($"/roles/{auditor.Id}", new UpdateRoleRequest("Reviewer", "Reads roles")).ShouldBeAsync(HttpStatusCode.OK);
        await admin.PutApiAsync($"/users/{TestUsers.NoRoleUser.Id}/roles", new SetUserRolesRequest([auditor.Id])).ShouldBeAsync(HttpStatusCode.OK);

        await admin.DeleteApiAsync($"/roles/{auditor.Id}").ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.RoleInUse);

        await admin.PutApiAsync($"/users/{TestUsers.NoRoleUser.Id}/roles", new SetUserRolesRequest([SystemRoles.CustomerId])).ShouldBeAsync(HttpStatusCode.OK);
        await admin.DeleteApiAsync($"/roles/{auditor.Id}").ShouldBeAsync(HttpStatusCode.NoContent);
        await admin.GetApiAsync($"/roles/{auditor.Id}").ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.RoleNotFound);
    }

    [Fact]
    public async Task TheLastSuperAdmin_CannotLockEveryoneOut()
    {
        using var admin = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);

        await admin.PostApiAsync($"/users/{TestUsers.SuperAdmin.Id}/deactivate").ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.LastSuperAdmin);
        await admin.PutApiAsync($"/users/{TestUsers.SuperAdmin.Id}/roles", new SetUserRolesRequest([SystemRoles.AdminId]))
            .ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.LastSuperAdmin);
        await admin.PutApiAsync($"/roles/{SystemRoles.SuperAdminId}/permissions", new SetRolePermissionsRequest([Permissions.RolesRead]))
            .ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.SuperAdminProtected);
        await admin.GetApiAsync("/roles").ShouldBeAsync(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Users_CanBeListedFilteredAndEdited()
    {
        using var admin = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);

        using var byRole = await admin.GetApiAsync("/users?role=Customer&pageSize=1");
        var page = await byRole.ReadAsync<Contracts.Common.PagedResponse<UserResponse>>();
        page.TotalCount.ShouldBe(2);
        page.Items.Count.ShouldBe(1);
        page.TotalPages.ShouldBe(2);
        using var bySearch = await admin.GetApiAsync("/users?search=WAREHOUSE");
        (await bySearch.ReadAsync<Contracts.Common.PagedResponse<UserResponse>>()).Items.ShouldHaveSingleItem().Id.ShouldBe(TestUsers.Warehouse1.Id);
        using var wildcard = await admin.GetApiAsync("/users?search=%25");
        (await wildcard.ReadAsync<Contracts.Common.PagedResponse<UserResponse>>()).TotalCount.ShouldBe(0);

        await admin.PutApiAsync($"/users/{TestUsers.CustomerA.Id}", new UpdateUserRequest(TestUsers.CustomerB.Email, "Clash"))
            .ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.DuplicateResource);
        using var updated = await admin.PutApiAsync($"/users/{TestUsers.CustomerA.Id}", new UpdateUserRequest("renamed@example.com", "Renamed"));
        (await updated.ReadAsync<UserResponse>()).Email.ShouldBe("renamed@example.com");
        await admin.GetApiAsync($"/users/{Guid.NewGuid()}").ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.UserNotFound);
        await admin.GetApiAsync("/users?pageSize=1000").ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    private static async Task<RoleResponse> CreateRoleAsync(HttpClient admin, string name, params string[] permissions)
    {
        using var response = await admin.PostApiAsync("/roles", new CreateRoleRequest(name, null, permissions));
        return await response.ReadAsync<RoleResponse>(HttpStatusCode.Created);
    }
}
