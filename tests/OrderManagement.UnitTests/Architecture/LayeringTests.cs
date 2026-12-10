using System.Reflection;
using Microsoft.EntityFrameworkCore;
using OrderManagement.Api.Endpoints;
using OrderManagement.Common.Application;
using OrderManagement.Common.Infrastructure;
using OrderManagement.Contracts.Orders;
using OrderManagement.Database;
using OrderManagement.Identity.Application.Auth;
using OrderManagement.Identity.Domain;
using OrderManagement.Identity.Infrastructure;
using OrderManagement.Orders.Application;
using OrderManagement.Orders.Domain;
using OrderManagement.Orders.Infrastructure;
using OrderManagement.Products.Application;
using OrderManagement.Products.Domain;
using OrderManagement.Products.Infrastructure;
using OrderManagement.SharedKernel;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Architecture;

/// <summary>
/// Rules about what may depend on what, and about how data is kept correct. The project references already make
/// the compiler refuse most violations; these tests make sure nobody loosens those references unnoticed.
/// </summary>
public sealed class LayeringTests
{
    private static readonly Assembly s_sharedKernel = typeof(ErrorCodes).Assembly;
    private static readonly Assembly s_contracts = typeof(OrderResponse).Assembly;
    private static readonly Assembly s_commonApplication = typeof(IUnitOfWork).Assembly;
    private static readonly Assembly s_commonInfrastructure = typeof(CommonModule).Assembly;
    private static readonly Assembly s_database = typeof(OmsDbContext).Assembly;

    private static readonly Assembly[] s_domains = [typeof(Order).Assembly, typeof(Product).Assembly, typeof(User).Assembly];
    private static readonly Assembly[] s_applications = [s_commonApplication, typeof(OrderService).Assembly, typeof(ProductService).Assembly, typeof(AuthService).Assembly];
    private static readonly Assembly[] s_infrastructures = [s_commonInfrastructure, typeof(OrdersModule).Assembly, typeof(ProductsModule).Assembly, typeof(IdentityModule).Assembly, s_database];

    public static TheoryData<string> Domains => [.. s_domains.Select(Name)];

    public static TheoryData<string> Applications => [.. s_applications.Select(Name)];

    [Theory]
    [MemberData(nameof(Domains))]
    public void Domain_KnowsNothingAboutDatabasesOrHttp(string domain) =>
        References(Load(domain)).ShouldAllBe(name => IsBaseLibrary(name) || name == Name(s_sharedKernel));

    [Fact]
    public void SharedKernelAndContracts_DoNotDependOnTheLayersAboveThem()
    {
        References(s_sharedKernel).ShouldAllBe(name => IsBaseLibrary(name));
        References(s_contracts).ShouldAllBe(name => IsBaseLibrary(name) || name == "FluentValidation" || name == Name(s_sharedKernel));
    }

    [Theory]
    [MemberData(nameof(Applications))]
    public void Application_DoesNotReachIntoInfrastructureOrTheWebFramework(string application)
    {
        var references = References(Load(application));

        references.ShouldNotContain(name => s_infrastructures.Select(Name).Contains(name));
        references.ShouldNotContain(name => name.StartsWith("Npgsql", StringComparison.Ordinal)
            || name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
            || name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("OrderManagement.Products.", new[] { "OrderManagement.Orders.", "OrderManagement.Identity." })]
    [InlineData("OrderManagement.Identity.", new[] { "OrderManagement.Orders.", "OrderManagement.Products." })]
    [InlineData("OrderManagement.Common.", new[] { "OrderManagement.Orders.", "OrderManagement.Products.", "OrderManagement.Identity." })]
    public void Modules_DependInOneDirectionOnly(string module, string[] forbidden)
    {
        // Orders may use Products (stock) and Identity (customers); nothing may use Orders, and Common uses no module.
        var assemblies = s_applications.Concat(s_infrastructures).Concat(s_domains)
            .Where(a => Name(a).StartsWith(module, StringComparison.Ordinal))
            .ToList();
        assemblies.ShouldNotBeEmpty();

        foreach (var assembly in assemblies)
        {
            References(assembly).ShouldNotContain(name => forbidden.Any(f => name.StartsWith(f, StringComparison.Ordinal)), Name(assembly));
        }
    }

    [Fact]
    public void Endpoints_GoThroughServices_NotStraightToTheDatabase()
    {
        var endpointTypes = typeof(OrderEndpoints).Assembly.GetTypes()
            .Where(t => string.Equals(t.Namespace, typeof(OrderEndpoints).Namespace, StringComparison.Ordinal));

        var touchingTheDatabase = endpointTypes
            .SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(m => m.GetParameters().Any(p => typeof(DbContext).IsAssignableFrom(p.ParameterType)))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}");

        touchingTheDatabase.ShouldBeEmpty();
    }

    [Fact]
    public void OnlyTheStockLedger_WritesStock()
    {
        // Stock changes through one conditional UPDATE in one place; nowhere else may write that column.
        var writers = SourceFiles("src")
            .Where(f => !f.Contains("Migrations", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f).Contains("SET stock_quantity", StringComparison.OrdinalIgnoreCase))
            .Select(Path.GetFileName);

        writers.ShouldBe(["StockLedger.cs"]);
    }

    [Fact]
    public void Correctness_NeverRestsOnInMemoryLocks()
    {
        // A lock in one process does nothing once there are two instances; the database is the only arbiter.
        string[] forbidden = ["SemaphoreSlim", "lock (", "Monitor.Enter", "Mutex", "ReaderWriterLock"];

        var serverCode = SourceFiles("src/Modules").Concat(SourceFiles("src/Common")).Concat(SourceFiles("src/Database")).ToList();
        serverCode.ShouldNotBeEmpty();

        var offenders = serverCode
            .Where(f => forbidden.Any(word => File.ReadAllText(f).Contains(word, StringComparison.Ordinal)))
            .Select(Path.GetFileName);

        offenders.ShouldBeEmpty();
    }

    private static Assembly Load(string name) => Assembly.Load(name);

    private static string Name(Assembly assembly) => assembly.GetName().Name!;

    private static List<string> References(Assembly assembly) => [.. assembly.GetReferencedAssemblies().Select(a => a.Name!)];

    private static bool IsBaseLibrary(string name) =>
        name is "netstandard" or "mscorlib" || name.StartsWith("System", StringComparison.Ordinal);

    private static IEnumerable<string> SourceFiles(string repoRelativeFolder) =>
        Directory.EnumerateFiles(RepoPaths.Resolve(repoRelativeFolder), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
}
