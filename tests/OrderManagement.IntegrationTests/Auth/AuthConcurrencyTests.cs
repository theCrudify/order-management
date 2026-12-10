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

/// <summary>Races around sign-in state. Each one is decided by a single atomic statement or a row lock in the database.</summary>
[Collection(ApiTests.Name)]
public sealed class AuthConcurrencyTests(IntegrationApiFactory factory) : AuthTestBase(factory)
{
    [Fact]
    public async Task SameRefreshTokenUsedTenTimesAtOnce_IsExchangedExactlyOnce()
    {
        using var client = Factory.CreateAnonymousClient();
        var login = await Factory.LoginAsync(TestUsers.CustomerA, client);

        var responses = await InParallelAsync(10, _ => client.PostApiAsync("/auth/refresh", new RefreshRequest(login.RefreshToken)));

        var winner = responses.Where(r => r.StatusCode == HttpStatusCode.OK).ShouldHaveSingleItem();
        responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized).ShouldBe(9);
        (await ActiveRefreshTokensAsync(TestUsers.CustomerA)).ShouldBe(1);

        // A double click is not theft: the session survives and the winner's new token still works.
        var replacement = await winner.ReadAsync<AuthResponse>();
        await client.PostApiAsync("/auth/refresh", new RefreshRequest(replacement.RefreshToken)).ShouldBeAsync(HttpStatusCode.OK);
        AllLoggedText().ShouldNotContain("RefreshTokenReuseDetected");
        Dispose(responses);
    }

    [Fact]
    public async Task UsedRefreshTokenComingBackLater_RevokesTheWholeSession()
    {
        using var client = Factory.CreateAnonymousClient();
        var login = await Factory.LoginAsync(TestUsers.CustomerA, client);
        using var refreshResponse = await client.PostApiAsync("/auth/refresh", new RefreshRequest(login.RefreshToken));
        var current = await refreshResponse.ReadAsync<AuthResponse>();

        Factory.Clock.Advance(TimeSpan.FromSeconds(11));
        await client.PostApiAsync("/auth/refresh", new RefreshRequest(login.RefreshToken))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidRefreshToken);

        await client.PostApiAsync("/auth/refresh", new RefreshRequest(current.RefreshToken))
            .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidRefreshToken);
        await client.GetApiAsync("/auth/me", current.AccessToken).ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.TokenStale);
        (await ActiveRefreshTokensAsync(TestUsers.CustomerA)).ShouldBe(0);
        AllLoggedText().ShouldContain("RefreshTokenReuseDetected");
    }

    [Fact]
    public async Task TwoSuperAdminsDeactivatingEachOther_LeaveOneStanding()
    {
        using (var setup = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin))
        {
            await setup.PutApiAsync($"/users/{TestUsers.Admin2.Id}/roles", new SetUserRolesRequest([SystemRoles.SuperAdminId])).ShouldBeAsync(HttpStatusCode.OK);
        }

        using var first = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);
        using var second = await Factory.CreateClientAsAsync(TestUsers.Admin2);

        var responses = await Task.WhenAll(
            Task.Run(() => first.PostApiAsync($"/users/{TestUsers.Admin2.Id}/deactivate"), Ct),
            Task.Run(() => second.PostApiAsync($"/users/{TestUsers.SuperAdmin.Id}/deactivate"), Ct));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        var activeSuperAdmins = await Factory.Database.ScalarAsync<long>(
            $"SELECT count(*) FROM oms.users u JOIN oms.user_roles ur ON ur.user_id = u.id WHERE u.is_active AND ur.role_id = '{SystemRoles.SuperAdminId}'", Ct);
        activeSuperAdmins.ShouldBe(1);
        Dispose(responses);
    }

    [Fact]
    public async Task TwentyWrongPasswordsAtOnce_AreAllCounted()
    {
        using var client = Factory.CreateAnonymousClient();
        var wrong = new LoginRequest(TestUsers.CustomerA.Email, "Wrong-Passw0rd-9");

        var responses = await InParallelAsync(20, _ => client.PostApiAsync("/auth/login", wrong));

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.Unauthorized || r.StatusCode == HttpStatusCode.TooManyRequests);
        (await Factory.Database.ScalarAsync<int>($"SELECT failed_login_count FROM oms.users WHERE id = '{TestUsers.CustomerA.Id}'", Ct)).ShouldBe(20);
        (await Factory.Database.ScalarAsync<bool>($"SELECT lockout_until IS NOT NULL FROM oms.users WHERE id = '{TestUsers.CustomerA.Id}'", Ct)).ShouldBeTrue();
        Dispose(responses);
    }

    [Fact]
    public async Task SameEmailRegisteredFiveTimesAtOnce_CreatesOneAccount()
    {
        using var client = Factory.CreateAnonymousClient();
        var request = new RegisterRequest("race@example.com", "Racer", NewPassword);

        var responses = await InParallelAsync(5, _ => client.PostApiAsync("/auth/register", request));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(4);
        (await Factory.Database.ScalarAsync<long>("SELECT count(*) FROM oms.users WHERE email = 'race@example.com'", Ct)).ShouldBe(1);
        Dispose(responses);
    }

    [Fact]
    public async Task SameResetTokenUsedFiveTimesAtOnce_WorksOnce()
    {
        using var client = Factory.CreateAnonymousClient();
        var token = await IssueResetTokenAsync(TestUsers.CustomerA);

        var responses = await InParallelAsync(5, _ => client.PostApiAsync("/auth/reset-password", new ResetPasswordRequest(token.Token, NewPassword)));

        responses.Count(r => r.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized).ShouldBe(4);
        Dispose(responses);
    }

    private static Task<HttpResponseMessage[]> InParallelAsync(int count, Func<int, Task<HttpResponseMessage>> send)
    {
        // Everyone waits at the gate, so the requests really overlap instead of running one after another.
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, count).Select(i => Task.Run(
            async () =>
            {
                await gate.Task;
                return await send(i);
            },
            Ct)).ToArray();
        gate.SetResult();
        return Task.WhenAll(tasks);
    }

    private static void Dispose(IEnumerable<HttpResponseMessage> responses)
    {
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    private Task<long> ActiveRefreshTokensAsync(TestUser user) =>
        Factory.Database.ScalarAsync<long>($"SELECT count(*) FROM oms.refresh_tokens WHERE user_id = '{user.Id}' AND revoked_at IS NULL", Ct);
}
