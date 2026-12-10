using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;
using OrderManagement.Contracts.Auth;
using OrderManagement.Database;
using OrderManagement.Identity.Application.Auth;
using OrderManagement.Identity.Application.Auth.Tokens;
using OrderManagement.Identity.Application.Users;
using OrderManagement.Identity.Domain;
using OrderManagement.Identity.Infrastructure.Seeding;
using Respawn;
using Respawn.Graph;
using Serilog.Core;
using Xunit;

namespace OrderManagement.Testing.Fixtures;

/// <summary>The real application, hosted in-process against a real PostgreSQL database.</summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    // A fresh signing key for every test run; none is stored in the repository.
    private readonly string _signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
    private Respawner? _respawner;
    private string? _passwordHash;

    public PostgresContainerFixture Database { get; } = new();

    public InMemoryLogSink Logs { get; } = new();

    public AdjustableTimeProvider Clock { get; } = new();

    public TokenForge TokenForge => new(Services.GetRequiredService<IOptions<JwtOptions>>().Value, Clock);

    public async ValueTask InitializeAsync()
    {
        await Database.InitializeAsync();
        await SeedAccessDataAsync();
    }

    /// <summary>Empties every table in the <c>oms</c> schema, then restores permissions, built-in roles and <see cref="TestUsers"/>.</summary>
    public async Task ResetDatabaseAsync()
    {
        await using (var connection = new NpgsqlConnection(Database.ConnectionString))
        {
            await connection.OpenAsync();
            _respawner ??= await Respawner.CreateAsync(connection, new RespawnerOptions
            {
                DbAdapter = DbAdapter.Postgres,
                SchemasToInclude = ["oms"],
                TablesToIgnore = [new Table("oms", "__ef_migrations_history")],
            });
            await _respawner.ResetAsync(connection);
        }

        Clock.Reset();
        await SeedAccessDataAsync();
    }

    public HttpClient CreateAnonymousClient() => CreateClient();

    /// <summary>
    /// A client signed in as <paramref name="user"/>. The token comes from the application's own token service,
    /// so issuer, audience, signature and claims are exactly what production would issue.
    /// </summary>
    public async Task<HttpClient> CreateClientAsAsync(TestUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await CreateAccessTokenAsync(user.Id));
        return client;
    }

    public async Task<string> CreateAccessTokenAsync(Guid userId)
    {
        await using var scope = Services.CreateAsyncScope();
        var profile = await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetAccessProfileAsync(userId, CancellationToken.None)
            ?? throw new InvalidOperationException($"User {userId} does not exist. Was the database reset without reseeding?");
        return scope.ServiceProvider.GetRequiredService<ITokenService>().CreateAccessToken(profile, Guid.NewGuid()).Value;
    }

    /// <summary>Signs in through the real endpoint and returns the tokens.</summary>
    public async Task<AuthResponse> LoginAsync(TestUser user, HttpClient? client = null)
    {
        ArgumentNullException.ThrowIfNull(user);
        using var owned = client is null ? CreateClient() : null;
        using var response = await (client ?? owned!).PostAsJsonAsync("/auth/login", new LoginRequest(user.Email, TestUsers.Password));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Database.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // Stated explicitly so hosts other than the test projects (the load runner) find the application too.
        builder.UseContentRoot(RepoPaths.Resolve("src/Api"));

        // Outside Development the host only serves published files; this points it at the UI's build output instead.
        builder.UseStaticWebAssets();
        builder.UseSetting("ConnectionStrings:Default", Database.ConnectionString);
        builder.UseSetting("Auth:Jwt:SigningKey", _signingKey);

        // Every test shares one client address; the limiter has its own test with a low limit.
        builder.UseSetting("Auth:RateLimit:PermitLimit", "100000");
        builder.UseSetting("Idempotency:CleanupEnabled", "false");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ILogEventSink>(Logs);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            ConfigureTestServices(services);
        });
    }

    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    private async Task SeedAccessDataAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RbacSeeder>().SyncAsync(CancellationToken.None);

        // Hashing is deliberately slow, so one hash is reused for every user and every reset.
        _passwordHash ??= scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash(TestUsers.Password);
        var db = scope.ServiceProvider.GetRequiredService<OmsDbContext>();
        var now = Clock.GetUtcNow();
        foreach (var testUser in TestUsers.All)
        {
            var user = User.Create(testUser.Email, testUser.FullName, now, testUser.Id);
            user.SetPassword(_passwordHash, now);
            if (testUser.RoleId is { } roleId)
            {
                user.ReplaceRoles([roleId], assignedBy: null, now);
            }

            db.Users.Add(user);
        }

        await db.SaveChangesAsync();

        // Seeding bumps the version a few times; tests are easier to read when everyone starts at 1.
        await db.Database.ExecuteSqlRawAsync("UPDATE oms.users SET token_version = 1");
    }
}
