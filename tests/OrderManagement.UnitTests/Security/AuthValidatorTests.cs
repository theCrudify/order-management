using OrderManagement.Contracts.Auth;
using OrderManagement.Contracts.Roles;
using OrderManagement.Contracts.Users;
using OrderManagement.SharedKernel.Security;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Security;

public sealed class AuthValidatorTests
{
    [Theory]
    [InlineData("shop@example.com", "Toko Sumber Rejeki", "Str0ng-Enough", true)]
    [InlineData("not-an-email", "Toko", "Str0ng-Enough", false)]
    [InlineData("shop@example.com", "", "Str0ng-Enough", false)]
    [InlineData("shop@example.com", "Toko", "Short1a", false)]
    [InlineData("shop@example.com", "Toko", "alllowercase123", false)]
    [InlineData("shop@example.com", "Toko", "ALLUPPERCASE123", false)]
    [InlineData("shop@example.com", "Toko", "NoDigitsInThisOne", false)]
    public void Register_RequiresEmailNameAndAStrongPassword(string email, string fullName, string password, bool expected) =>
        new RegisterRequestValidator().Validate(new RegisterRequest(email, fullName, password)).IsValid.ShouldBe(expected);

    [Fact]
    public void Login_OnlyNeedsBothFields_SoPasswordRulesAreNotLeaked()
    {
        var validator = new LoginRequestValidator();

        validator.Validate(new LoginRequest("a@example.com", "x")).IsValid.ShouldBeTrue();
        validator.Validate(new LoginRequest("", "")).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void RoleLists_MustBeNonEmptyUniqueAndKnown()
    {
        var id = Guid.NewGuid();

        new SetUserRolesRequestValidator().Validate(new SetUserRolesRequest([id])).IsValid.ShouldBeTrue();
        new SetUserRolesRequestValidator().Validate(new SetUserRolesRequest([id, id])).IsValid.ShouldBeFalse();
        new SetUserRolesRequestValidator().Validate(new SetUserRolesRequest([])).IsValid.ShouldBeFalse();
        new SetUserRolesRequestValidator().Validate(new SetUserRolesRequest(null!)).IsValid.ShouldBeFalse();
        new SetRolePermissionsRequestValidator().Validate(new SetRolePermissionsRequest([Permissions.UsersRead])).IsValid.ShouldBeTrue();
        new SetRolePermissionsRequestValidator().Validate(new SetRolePermissionsRequest(["users.fly"])).IsValid.ShouldBeFalse();
        new SetRolePermissionsRequestValidator().Validate(new SetRolePermissionsRequest(null!)).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(1, 100, true)]
    [InlineData(0, 20, false)]
    [InlineData(1, 101, false)]
    public void UserQuery_LimitsPaging(int? page, int? pageSize, bool expected) =>
        new UserQueryParametersValidator().Validate(new UserQueryParameters(Page: page, PageSize: pageSize)).IsValid.ShouldBe(expected);
}
