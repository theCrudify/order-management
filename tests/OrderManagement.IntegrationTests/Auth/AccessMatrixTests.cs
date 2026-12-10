using System.Net;
using OrderManagement.IntegrationTests.Api;
using OrderManagement.Testing;
using Shouldly;
using Xunit;

namespace OrderManagement.IntegrationTests.Auth;

/// <summary>
/// Who may call what. The table is written out by hand on purpose: it is the specification, and it must not
/// be derived from the role definitions it is checking. Every new endpoint adds a row here.
/// </summary>
[Collection(ApiTests.Name)]
public sealed class AccessMatrixTests(IntegrationApiFactory factory)
{
    private const string Anonymous = "Anonymous";
    private const string SignedIn = "NoRole,CustomerA,CustomerB,Warehouse,Admin,SuperAdmin";
    private const string AdminAndUp = "Admin,SuperAdmin";
    private const string SuperAdminOnly = "SuperAdmin";
    private const string ProductReaders = "CustomerA,CustomerB,Warehouse,Admin,SuperAdmin";
    private const string StockKeepers = "Warehouse,SuperAdmin";
    private const string OrderReaders = "CustomerA,CustomerB,Warehouse,Admin,SuperAdmin";

    private static readonly string[] s_actors = [Anonymous, "NoRole", "CustomerA", "CustomerB", "Warehouse", "Admin", "SuperAdmin"];

    private static readonly (string Method, string Path, string Allowed)[] s_matrix =
    [
        ("GET", "/auth/me", SignedIn),
        ("GET", "/auth/sessions", SignedIn),
        ("DELETE", "/auth/sessions/{id}", SignedIn),
        ("GET", "/users", AdminAndUp),
        ("GET", "/users/{id}", AdminAndUp),
        ("POST", "/users", SuperAdminOnly),
        ("PUT", "/users/{id}", SuperAdminOnly),
        ("PUT", "/users/{id}/roles", SuperAdminOnly),
        ("POST", "/users/{id}/deactivate", SuperAdminOnly),
        ("POST", "/users/{id}/activate", SuperAdminOnly),
        ("POST", "/users/{id}/password-reset-token", SuperAdminOnly),
        ("GET", "/roles", SuperAdminOnly),
        ("GET", "/roles/{id}", SuperAdminOnly),
        ("GET", "/permissions", SuperAdminOnly),
        ("POST", "/roles", SuperAdminOnly),
        ("PUT", "/roles/{id}", SuperAdminOnly),
        ("DELETE", "/roles/{id}", SuperAdminOnly),
        ("PUT", "/roles/{id}/permissions", SuperAdminOnly),
        ("GET", "/products", ProductReaders),
        ("GET", "/products/{id}", ProductReaders),
        ("POST", "/products", StockKeepers),
        ("PUT", "/products/{id}", StockKeepers),
        ("POST", "/products/{id}/restock", StockKeepers),
        ("POST", "/orders", "CustomerA,CustomerB,Admin,SuperAdmin"),
        ("GET", "/orders", OrderReaders),
        ("GET", "/orders/{id}", OrderReaders),
        ("GET", "/orders/{id}/history", OrderReaders),
        ("PATCH", "/orders/{id}/status", OrderReaders),
        ("POST", "/orders/{id}/cancel", "CustomerA,CustomerB,Admin,SuperAdmin"),
    ];

    public static TheoryData<string, string, string, bool> Cases()
    {
        var data = new TheoryData<string, string, string, bool>();
        foreach (var (method, path, allowed) in s_matrix)
        {
            foreach (var actor in s_actors)
            {
                data.Add(method, path, actor, allowed.Split(',').Contains(actor));
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Endpoint_AdmitsExactlyTheActorsInTheMatrix(string method, string path, string actor, bool allowed)
    {
        var isAnonymous = string.Equals(actor, Anonymous, StringComparison.Ordinal);
        using var client = isAnonymous ? factory.CreateAnonymousClient() : await factory.CreateClientAsAsync(UserFor(actor));

        // An unknown id and an empty body: enough to pass or fail authorization without changing any data.
        using var response = await client.SendAsync(
            new HttpMethod(method), path.Replace("{id}", Guid.NewGuid().ToString(), StringComparison.Ordinal), method is "POST" or "PUT" or "PATCH" ? new { } : null);

        if (isAnonymous)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }
        else if (!allowed)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
        else
        {
            response.StatusCode.ShouldBeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent, HttpStatusCode.BadRequest, HttpStatusCode.NotFound);
        }
    }

    private static TestUser UserFor(string actor) => actor switch
    {
        "NoRole" => TestUsers.NoRoleUser,
        "CustomerA" => TestUsers.CustomerA,
        "CustomerB" => TestUsers.CustomerB,
        "Warehouse" => TestUsers.Warehouse1,
        "Admin" => TestUsers.Admin1,
        _ => TestUsers.SuperAdmin,
    };
}
