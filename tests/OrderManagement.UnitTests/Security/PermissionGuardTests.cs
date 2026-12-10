using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using OrderManagement.Api.Security;
using OrderManagement.Common.Application.Security;
using OrderManagement.Identity.Application.Auth.Tokens;
using OrderManagement.SharedKernel.Exceptions;
using OrderManagement.SharedKernel.Security;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Security;

public sealed class PermissionGuardTests
{
    private static readonly Guid s_me = Guid.NewGuid();
    private static readonly Guid s_someoneElse = Guid.NewGuid();

    [Fact]
    public void Require_ThrowsForbiddenNamingTheMissingPermission()
    {
        var guard = new PermissionGuard(new FakeCurrentUser(s_me, Permissions.ProductsRead));

        Should.NotThrow(() => guard.Require(Permissions.ProductsRead));
        Should.Throw<ForbiddenException>(() => guard.Require(Permissions.ProductsManage)).RequiredPermission.ShouldBe(Permissions.ProductsManage);
    }

    [Theory]
    [InlineData(new[] { Permissions.OrdersReadOwn }, true, true)]
    [InlineData(new[] { Permissions.OrdersReadOwn }, false, false)]
    [InlineData(new[] { Permissions.OrdersReadAll }, false, true)]
    [InlineData(new[] { Permissions.OrdersReadOwn, Permissions.OrdersReadAll }, false, true)]
    [InlineData(new string[0], true, false)]
    public void OwnOrAny_OwnAppliesOnlyToTheOwner(string[] permissions, bool isOwner, bool expected)
    {
        var guard = new PermissionGuard(new FakeCurrentUser(s_me, permissions));
        var ownerId = isOwner ? s_me : s_someoneElse;

        guard.CanAccess(ownerId, Permissions.OrdersReadOwn, Permissions.OrdersReadAll).ShouldBe(expected);
        if (expected)
        {
            Should.NotThrow(() => guard.RequireOwnOrAny(ownerId, Permissions.OrdersReadOwn, Permissions.OrdersReadAll));
        }
        else
        {
            Should.Throw<ForbiddenException>(() => guard.RequireOwnOrAny(ownerId, Permissions.OrdersReadOwn, Permissions.OrdersReadAll));
        }
    }

    [Theory]
    [InlineData(Permissions.UsersRead, true)]
    [InlineData(Permissions.UsersManage, false)]
    public async Task AuthorizationHandler_ReadsThePermissionClaim_NotTheRoleName(string required, bool expected)
    {
        var identity = new ClaimsIdentity(
            [new Claim(JwtClaims.Permission, Permissions.UsersRead), new Claim(JwtClaims.Role, SystemRoles.SuperAdmin)], "Bearer");
        var context = new AuthorizationHandlerContext([new PermissionRequirement(required)], new ClaimsPrincipal(identity), resource: null);

        await new PermissionAuthorizationHandler().HandleAsync(context);

        context.HasSucceeded.ShouldBe(expected);
    }
}
