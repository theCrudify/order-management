using System.Net;
using OrderManagement.Contracts.Auth;
using OrderManagement.Contracts.Users;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Security;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Auth;

[Collection(ApiTests.Name)]
public sealed class AuthFlowTests(IntegrationApiFactory factory) : AuthTestBase(factory)
{
    [Fact]
    public async Task Login_Me_Refresh_Logout()
    {
        using var client = Factory.CreateAnonymousClient();
        var login = await Factory.LoginAsync(TestUsers.CustomerA, client);
        login.TokenType.ShouldBe("Bearer");
        login.ExpiresIn.ShouldBeInRange(1, 15 * 60);

        using var meResponse = await client.GetApiAsync("/auth/me", login.AccessToken);
        var me = await meResponse.ReadAsync<CurrentUserResponse>();
        me.Email.ShouldBe(TestUsers.CustomerA.Email);
        me.Roles.ShouldBe([SystemRoles.Customer]);
        me.Permissions.ShouldContain(Permissions.OrdersCreate);
        me.Permissions.ShouldNotContain(Permissions.UsersRead);

        using var refreshResponse = await client.PostApiAsync("/auth/refresh", new RefreshRequest(login.RefreshToken));
        var refreshed = await refreshResponse.ReadAsync<AuthResponse>();
        refreshed.RefreshToken.ShouldNotBe(login.RefreshToken);

        // The old refresh token is spent the moment it is exchanged.
        await client.PostApiAsync("/auth/refresh", new RefreshRequest(login.RefreshToken))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.RefreshTokenAlreadyUsed);

        await client.PostApiAsync("/auth/logout", new RefreshRequest(refreshed.RefreshToken), refreshed.AccessToken).ShouldBeAsync(HttpStatusCode.NoContent);
        await client.PostApiAsync("/auth/refresh", new RefreshRequest(refreshed.RefreshToken))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidRefreshToken);
    }

    [Fact]
    public async Task LogoutAll_EndsEverySessionAndAccessToken()
    {
        using var client = Factory.CreateAnonymousClient();
        var first = await Factory.LoginAsync(TestUsers.CustomerA, client);
        var second = await Factory.LoginAsync(TestUsers.CustomerA, client);

        await client.PostApiAsync("/auth/logout-all", bearer: first.AccessToken).ShouldBeAsync(HttpStatusCode.NoContent);

        await client.GetApiAsync("/auth/me", second.AccessToken).ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.TokenStale);
        await client.PostApiAsync("/auth/refresh", new RefreshRequest(first.RefreshToken)).ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidRefreshToken);
        await client.PostApiAsync("/auth/refresh", new RefreshRequest(second.RefreshToken)).ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidRefreshToken);
    }

    [Fact]
    public async Task Sessions_ListOwnAndRevokeOne()
    {
        using var client = Factory.CreateAnonymousClient();
        var first = await Factory.LoginAsync(TestUsers.CustomerA, client);
        var second = await Factory.LoginAsync(TestUsers.CustomerA, client);
        await Factory.LoginAsync(TestUsers.CustomerB, client);

        using var listResponse = await client.GetApiAsync("/auth/sessions", first.AccessToken);
        var sessions = await listResponse.ReadAsync<List<SessionResponse>>();
        sessions.Count.ShouldBe(2);
        var other = sessions.Single(s => !s.IsCurrent);

        using var revoke = await client.SendAsync(HttpMethod.Delete, $"/auth/sessions/{other.Id}", bearer: first.AccessToken);
        revoke.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await client.PostApiAsync("/auth/refresh", new RefreshRequest(second.RefreshToken)).ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidRefreshToken);
        await client.SendAsync(HttpMethod.Delete, $"/auth/sessions/{Guid.NewGuid()}", bearer: first.AccessToken)
            .ShouldBeProblemAsync(HttpStatusCode.NotFound, ErrorCodes.SessionNotFound);
    }

    [Fact]
    public async Task ChangePassword_NeedsTheOldOne_AndEndsOtherSessions()
    {
        using var client = Factory.CreateAnonymousClient();
        var current = await Factory.LoginAsync(TestUsers.CustomerA, client);
        var other = await Factory.LoginAsync(TestUsers.CustomerA, client);

        await client.PostApiAsync("/auth/change-password", new ChangePasswordRequest("Wrong-Passw0rd-9", NewPassword), current.AccessToken)
            .ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.WrongPassword);
        await client.PostApiAsync("/auth/change-password", new ChangePasswordRequest(TestUsers.Password, NewPassword), current.AccessToken)
            .ShouldBeAsync(HttpStatusCode.NoContent);

        await client.PostApiAsync("/auth/refresh", new RefreshRequest(other.RefreshToken)).ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidRefreshToken);
        await client.PostApiAsync("/auth/refresh", new RefreshRequest(current.RefreshToken)).ShouldBeAsync(HttpStatusCode.OK);
        await client.PostApiAsync("/auth/login", new LoginRequest(TestUsers.CustomerA.Email, TestUsers.Password))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
        await client.PostApiAsync("/auth/login", new LoginRequest(TestUsers.CustomerA.Email, NewPassword)).ShouldBeAsync(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CreatedUser_ActivatesWithOneTimeToken_ThenSignsIn()
    {
        using var admin = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);
        using var anonymous = Factory.CreateAnonymousClient();
        using var createResponse = await admin.PostApiAsync("/users", new CreateUserRequest("New.Person@Example.com", "New Person", [SystemRoles.CustomerId]));
        var created = await createResponse.ReadAsync<CreateUserResponse>(HttpStatusCode.Created);
        created.User.Email.ShouldBe("new.person@example.com");
        created.User.IsActivated.ShouldBeFalse();
        created.ActivationToken.Purpose.ShouldBe("Activation");
        createResponse.Headers.Location!.ToString().ShouldBe($"/users/{created.User.Id}");

        await anonymous.PostApiAsync("/auth/login", new LoginRequest(created.User.Email, NewPassword))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
        await anonymous.PostApiAsync("/auth/activate", new ActivateAccountRequest(created.ActivationToken.Token, NewPassword)).ShouldBeAsync(HttpStatusCode.NoContent);
        await anonymous.PostApiAsync("/auth/login", new LoginRequest(created.User.Email, NewPassword)).ShouldBeAsync(HttpStatusCode.OK);

        await anonymous.PostApiAsync("/auth/activate", new ActivateAccountRequest(created.ActivationToken.Token, NewPassword))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidToken);
        await admin.PostApiAsync("/users", new CreateUserRequest("new.person@example.com", "Twin", [SystemRoles.CustomerId]))
            .ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.DuplicateResource);
    }

    [Fact]
    public async Task ResetToken_IsSingleUse_Expires_AndIsReplacedByANewerOne()
    {
        using var anonymous = Factory.CreateAnonymousClient();
        var replaced = await IssueResetTokenAsync(TestUsers.CustomerA);
        var expired = await IssueResetTokenAsync(TestUsers.CustomerA);
        expired.Purpose.ShouldBe("PasswordReset");

        await anonymous.PostApiAsync("/auth/reset-password", new ResetPasswordRequest(replaced.Token, NewPassword))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidToken);

        Factory.Clock.Advance(TimeSpan.FromMinutes(31));
        await anonymous.PostApiAsync("/auth/reset-password", new ResetPasswordRequest(expired.Token, NewPassword))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidToken);

        var valid = await IssueResetTokenAsync(TestUsers.CustomerA);
        await anonymous.PostApiAsync("/auth/reset-password", new ResetPasswordRequest(valid.Token, NewPassword)).ShouldBeAsync(HttpStatusCode.NoContent);
        await anonymous.PostApiAsync("/auth/reset-password", new ResetPasswordRequest(valid.Token, NewPassword))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidToken);
        await anonymous.PostApiAsync("/auth/login", new LoginRequest(TestUsers.CustomerA.Email, NewPassword)).ShouldBeAsync(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Register_CreatesACustomer_AndIgnoresAnyRoleInTheBody()
    {
        using var client = Factory.CreateAnonymousClient();

        using var response = await client.PostApiAsync("/auth/register", new { email = "shop@example.com", fullName = "Shop", password = NewPassword, roleIds = new[] { SystemRoles.SuperAdminId } });

        var registered = await response.ReadAsync<AuthResponse>(HttpStatusCode.Created);
        registered.User.Roles.ShouldBe([SystemRoles.Customer]);
        await client.PostApiAsync("/auth/register", new RegisterRequest("shop@example.com", "Shop", NewPassword))
            .ShouldBeProblemAsync(HttpStatusCode.Conflict, ErrorCodes.DuplicateResource);
        await client.PostApiAsync("/auth/register", new RegisterRequest("not-an-email", "Shop", "short"))
            .ShouldBeProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task CookieMode_KeepsTheRefreshTokenOutOfTheBody()
    {
        using var client = Factory.CreateAnonymousClient();

        using var loginResponse = await client.PostApiAsync("/auth/login", new LoginRequest(TestUsers.CustomerA.Email, TestUsers.Password, UseCookie: true));
        var login = await loginResponse.ReadAsync<AuthResponse>();
        login.RefreshToken.ShouldBeNull();
        var setCookie = loginResponse.Headers.GetValues("Set-Cookie").Single();
        setCookie.ShouldStartWith("oms_rt=");
        foreach (var attribute in new[] { "httponly", "secure", "samesite=strict", "path=/auth" })
        {
            setCookie.ShouldContain(attribute, Case.Insensitive);
        }

        using var refreshResponse = await client.SendAsync(HttpMethod.Post, "/auth/refresh", cookie: CookiePair(setCookie));
        var refreshed = await refreshResponse.ReadAsync<AuthResponse>();
        refreshed.RefreshToken.ShouldBeNull();
        var rotated = CookiePair(refreshResponse.Headers.GetValues("Set-Cookie").Single());
        rotated.ShouldNotBe(CookiePair(setCookie));

        using var logout = await client.SendAsync(HttpMethod.Post, "/auth/logout", bearer: refreshed.AccessToken, cookie: rotated);
        logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await client.SendAsync(HttpMethod.Post, "/auth/refresh", cookie: rotated).ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidRefreshToken);
    }

    [Fact]
    public async Task Logs_NeverContainPasswordsOrTokens()
    {
        using var client = Factory.CreateAnonymousClient();
        var login = await Factory.LoginAsync(TestUsers.Admin1, client);
        using var refreshResponse = await client.PostApiAsync("/auth/refresh", new RefreshRequest(login.RefreshToken));
        var refreshed = await refreshResponse.ReadAsync<AuthResponse>();
        await client.GetApiAsync("/users", refreshed.AccessToken).ShouldBeAsync(HttpStatusCode.OK);
        await client.PostApiAsync("/auth/login", new LoginRequest(TestUsers.Admin1.Email, "Wrong-Passw0rd-9")).ShouldBeAsync(HttpStatusCode.Unauthorized);
        var reset = await IssueResetTokenAsync(TestUsers.CustomerB);
        await client.PostApiAsync("/auth/reset-password", new ResetPasswordRequest(reset.Token, NewPassword)).ShouldBeAsync(HttpStatusCode.NoContent);

        var logged = AllLoggedText();

        logged.ShouldContain("LoginSucceeded");
        logged.ShouldContain("LoginFailed");
        foreach (var secret in new[] { TestUsers.Password, NewPassword, "Wrong-Passw0rd-9", login.AccessToken, login.RefreshToken!, refreshed.AccessToken, refreshed.RefreshToken!, reset.Token })
        {
            logged.ShouldNotContain(secret);
        }

        logged.ShouldNotContain(TestUsers.Admin1.Email); // failed sign-ins are logged by hash, not by address
    }

    private static string CookiePair(string setCookie) => setCookie.Split(';')[0];
}
