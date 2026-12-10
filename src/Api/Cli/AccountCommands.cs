using OrderManagement.Identity.Infrastructure.Seeding;
using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Api.Cli;

/// <summary>
/// One-off maintenance commands, run as <c>dotnet run --project src/Api -- &lt;command&gt;</c>.
/// Passwords are read from configuration (environment variables or user-secrets), never from arguments or files.
/// </summary>
public static partial class AccountCommands
{
    public const string SyncPermissions = "sync-permissions";
    public const string CreateSuperAdmin = "create-superadmin";
    public const string SeedDemoUsers = "seed-demo-users";
    private const int MinimumPasswordLength = 10;

    public static bool IsCommand(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Length > 0 && args[0] is SyncPermissions or CreateSuperAdmin or SeedDemoUsers;
    }

    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(IServiceProvider services, IConfiguration configuration, string[] args)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(args);
        await using var scope = services.CreateAsyncScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(AccountCommands).FullName!);
        var accounts = scope.ServiceProvider.GetRequiredService<AccountSeeder>();
        await scope.ServiceProvider.GetRequiredService<RbacSeeder>().SyncAsync(CancellationToken.None);
        LogPermissionsSynced(logger);

        switch (args[0])
        {
            case CreateSuperAdmin:
                var email = OptionValue(args, "--email");
                var password = configuration["Seed:SuperAdminPassword"];
                if (string.IsNullOrWhiteSpace(email) || !IsUsable(password))
                {
                    LogMissingInput(logger, "--email <email> and Seed__SuperAdminPassword (at least 10 characters)");
                    return 1;
                }

                var created = await accounts.EnsureUserAsync(id: null, email, "Super Admin", password!, SystemRoles.SuperAdminId, resetPassword: false, CancellationToken.None);
                LogAccountsSeeded(logger, created ? 1 : 0, 1);
                return 0;

            case SeedDemoUsers:
                var demoPassword = configuration["Seed:DemoPassword"];
                if (!IsUsable(demoPassword))
                {
                    LogMissingInput(logger, "Seed__DemoPassword (at least 10 characters)");
                    return 1;
                }

                var reset = args.Contains("--reset-password", StringComparer.Ordinal);
                var createdCount = 0;
                foreach (var account in DemoAccounts.All)
                {
                    createdCount += await accounts.EnsureUserAsync(account.Id, account.Email, account.FullName, demoPassword!, account.RoleId, reset, CancellationToken.None) ? 1 : 0;
                }

                LogAccountsSeeded(logger, createdCount, DemoAccounts.All.Count);
                return 0;

            default:
                return 0;
        }
    }

    private static bool IsUsable(string? password) => password is { Length: >= MinimumPasswordLength };

    private static string? OptionValue(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Permissions and built-in roles are in sync")]
    private static partial void LogPermissionsSynced(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Accounts created: {Created} of {Requested} (existing accounts were left unchanged)")]
    private static partial void LogAccountsSeeded(ILogger logger, int created, int requested);

    [LoggerMessage(Level = LogLevel.Error, Message = "Missing input: {Required}")]
    private static partial void LogMissingInput(ILogger logger, string required);
}
