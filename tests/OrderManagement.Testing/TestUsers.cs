using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Testing;

/// <summary>The cast every test can rely on. They are recreated whenever the database is reset.</summary>
public static class TestUsers
{
    /// <summary>Shared by all test users; it exists only inside the throwaway test database.</summary>
    public const string Password = "Test-Passw0rd-1";

    public static TestUser SuperAdmin { get; } = New(1, "superadmin", "Test SuperAdmin", SystemRoles.SuperAdminId);

    public static TestUser Admin1 { get; } = New(2, "admin1", "Test Admin One", SystemRoles.AdminId);

    public static TestUser Admin2 { get; } = New(3, "admin2", "Test Admin Two", SystemRoles.AdminId);

    public static TestUser Warehouse1 { get; } = New(4, "warehouse1", "Test Warehouse", SystemRoles.WarehouseId);

    public static TestUser CustomerA { get; } = New(5, "customer-a", "Test Customer A", SystemRoles.CustomerId);

    public static TestUser CustomerB { get; } = New(6, "customer-b", "Test Customer B", SystemRoles.CustomerId);

    public static TestUser NoRoleUser { get; } = New(7, "norole", "Test No Role", roleId: null);

    public static IReadOnlyList<TestUser> All { get; } = [SuperAdmin, Admin1, Admin2, Warehouse1, CustomerA, CustomerB, NoRoleUser];

    private static TestUser New(int n, string name, string fullName, Guid? roleId) =>
        new(new Guid($"40000000-0000-0000-0000-{n:D12}"), $"{name}@test.local", fullName, roleId);
}
