using System.Text.RegularExpressions;
using OrderManagement.SharedKernel.Security;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Security;

public sealed class PermissionsTests
{
    [Fact]
    public void Codes_AreUniqueDescribedAndConsistentlyNamed()
    {
        Permissions.All.Select(p => p.Code).ShouldBeUnique();
        Permissions.All.ShouldAllBe(p => Regex.IsMatch(p.Code, "^[a-z]+(\\.[a-z]+){1,2}$", RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1)));
        Permissions.All.ShouldAllBe(p => !string.IsNullOrWhiteSpace(p.Description) && !string.IsNullOrWhiteSpace(p.Group));
        Permissions.Codes.Count.ShouldBe(Permissions.All.Count);
    }

    [Fact]
    public void BuiltInRoles_OnlyUseKnownPermissions_AndSuperAdminHoldsThemAll()
    {
        SystemRoles.All.Select(r => r.Id).ShouldBeUnique();
        SystemRoles.All.SelectMany(r => r.Permissions).ShouldAllBe(code => Permissions.Codes.Contains(code));
        SystemRoles.All.Single(r => r.Id == SystemRoles.SuperAdminId).Permissions.Order().ShouldBe(Permissions.Codes.Order());
        SystemRoles.SuperAdminProtectedPermissions.ShouldBe([Permissions.RolesManage, Permissions.UsersManage]);
    }

    [Fact]
    public void OnlySuperAdmin_CanManageUsersAndRoles()
    {
        var holders = SystemRoles.All
            .Where(r => r.Permissions.Contains(Permissions.UsersManage) || r.Permissions.Contains(Permissions.RolesManage))
            .Select(r => r.Name);

        holders.ShouldBe([SystemRoles.SuperAdmin]);
    }
}
