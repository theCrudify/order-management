using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Contracts.Auth;
using OrderManagement.SharedKernel.Security;
using OrderManagement.Web.Services;

namespace OrderManagement.Web.Tests.Services;

/// <summary>What the lab checks before it sends anything.</summary>
public sealed class LabRunnerTests : WebTestBase
{
    private static readonly string[] s_staff =
    [
        Permissions.OrdersReadAll, Permissions.OrdersStatusConfirm, Permissions.OrdersStatusShip,
        Permissions.OrdersCancelAny, Permissions.ProductsManage,
    ];

    private LabRunner Lab => field ??= new LabRunner(Services.GetRequiredService<HttpClient>());

    [Fact]
    public void BeforeAnyoneSignedIn_NothingCanRun()
    {
        Lab.Validate(new LabSettings(15, 10, 2)).Errors.ShouldHaveSingleItem().ShouldContain("Belum ada akun yang login");
    }

    [Theory]
    [InlineData(0, 1, 2, "Stok awal")]
    [InlineData(15, 0, 2, "Unit per order harus")]
    [InlineData(15, 10, 1, "Request bersamaan")]
    [InlineData(15, 10, 21, "Request bersamaan")]
    [InlineData(5, 10, 2, "melebihi stok awal")]
    public void NumbersThatCannotWork_AreRefused(int stock, int quantity, int parallel, string expected)
    {
        Lab.Validate(new LabSettings(stock, quantity, parallel)).Errors.ShouldContain(e => e.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ARoleNobodySignedInAs_IsNamed()
    {
        Api.On(HttpMethod.Post, "/auth/login", _ => FakeApi.Json(Session("token-1", Permissions.OrdersCreate)));
        await Lab.SignInAsync(["customer@demo.local"], "irrelevant");

        var errors = Lab.Validate(new LabSettings(15, 10, 2)).Errors;

        errors.Count.ShouldBe(2);
        errors.ShouldContain(e => e.Contains("akun admin", StringComparison.Ordinal));
        errors.ShouldContain(e => e.Contains("pengelola produk", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFailedSignIn_AndStockEnoughForEveryOrder_AreWarnings_NotErrors()
    {
        AuthResponse?[] sessions = [Session("token-1", s_staff), Session("token-2", Permissions.OrdersCreate), null];
        var next = 0;
        Api.On(HttpMethod.Post, "/auth/login", _ => sessions[next++] is { } session ? FakeApi.Json(session) : FakeApi.Problem(401, "INVALID_CREDENTIALS"));
        await Lab.SignInAsync(["staff@demo.local", "customer@demo.local", "typo@demo.local"], "irrelevant");

        var (errors, warnings) = Lab.Validate(new LabSettings(20, 10, 2));

        errors.ShouldBeEmpty();
        warnings.ShouldContain(w => w.Contains("1 akun gagal login", StringComparison.Ordinal));
        warnings.ShouldContain(w => w.Contains("tidak akan menunjukkan penolakan", StringComparison.Ordinal));
    }
}
