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
public sealed class LoginProtectionTests(IntegrationApiFactory factory) : AuthTestBase(factory)
{
    private const string WrongPassword = "Wrong-Passw0rd-9";

    [Fact]
    public async Task EveryKindOfFailedLogin_LooksTheSame()
    {
        using var admin = await Factory.CreateClientAsAsync(TestUsers.SuperAdmin);
        using var client = Factory.CreateAnonymousClient();
        await admin.PostApiAsync($"/users/{TestUsers.CustomerB.Id}/deactivate").ShouldBeAsync(HttpStatusCode.OK);
        await admin.PostApiAsync("/users", new CreateUserRequest("pending@example.com", "Pending", [SystemRoles.CustomerId])).ShouldBeAsync(HttpStatusCode.Created);

        var details = new List<string?>();
        foreach (var (email, password) in new[]
                 {
                     ("nobody@example.com", TestUsers.Password),
                     (TestUsers.CustomerA.Email, WrongPassword),
                     (TestUsers.CustomerB.Email, TestUsers.Password),
                     ("pending@example.com", TestUsers.Password),
                 })
        {
            var body = await client.PostApiAsync("/auth/login", new LoginRequest(email, password))
                .ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
            details.Add(body.GetProperty("detail").GetString());
        }

        details.Distinct(StringComparer.Ordinal).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task FiveFailures_LockTheAccount_UntilTheLockoutPasses()
    {
        using var client = Factory.CreateAnonymousClient();
        var wrong = new LoginRequest(TestUsers.CustomerA.Email, WrongPassword);
        var right = new LoginRequest(TestUsers.CustomerA.Email, TestUsers.Password);
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            await client.PostApiAsync("/auth/login", wrong).ShouldBeProblemAsync(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
        }

        using var fifth = await client.PostApiAsync("/auth/login", wrong);
        await fifth.ShouldBeProblemAsync(HttpStatusCode.TooManyRequests, ErrorCodes.AccountLocked);
        int.Parse(fifth.Headers.GetValues("Retry-After").Single(), System.Globalization.CultureInfo.InvariantCulture).ShouldBeInRange(1, 15 * 60);

        // Even the right password is refused while the lock holds.
        await client.PostApiAsync("/auth/login", right).ShouldBeProblemAsync(HttpStatusCode.TooManyRequests, ErrorCodes.AccountLocked);

        Factory.Clock.Advance(TimeSpan.FromMinutes(16));
        await client.PostApiAsync("/auth/login", right).ShouldBeAsync(HttpStatusCode.OK);
        (await Factory.Database.ScalarAsync<int>($"SELECT failed_login_count FROM oms.users WHERE id = '{TestUsers.CustomerA.Id}'", Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task AnonymousAuthEndpoints_AreRateLimited()
    {
        await using var limited = Factory.WithWebHostBuilder(b => b.UseSetting("Auth:RateLimit:PermitLimit", "3"));
        using var client = limited.CreateClient();
        var request = new LoginRequest("nobody@example.com", WrongPassword);
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await client.PostApiAsync("/auth/login", request).ShouldBeAsync(HttpStatusCode.Unauthorized);
        }

        using var rejected = await client.PostApiAsync("/auth/login", request);

        await rejected.ShouldBeProblemAsync(HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
        rejected.Headers.Contains("Retry-After").ShouldBeTrue();
    }
}
