using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Identity.Infrastructure.Seeding;

/// <summary>Demo users with fixed ids, so demo orders, api.http and the docs can refer to them. No credentials here.</summary>
public static class DemoAccounts
{
    public static IReadOnlyList<DemoAccount> All { get; } =
    [
        new(Id(1), "admin1@demo.local", "Ayu Admin", SystemRoles.AdminId),
        new(Id(2), "admin2@demo.local", "Bima Admin", SystemRoles.AdminId),
        new(Id(3), "admin3@demo.local", "Citra Admin", SystemRoles.AdminId),
        new(Id(4), "warehouse1@demo.local", "Dedi Gudang", SystemRoles.WarehouseId),
        new(Id(5), "warehouse2@demo.local", "Eka Gudang", SystemRoles.WarehouseId),
        new(Id(11), "customer1@demo.local", "Toko Sumber Rejeki", SystemRoles.CustomerId),
        new(Id(12), "customer2@demo.local", "Warung Bu Tini", SystemRoles.CustomerId),
        new(Id(13), "customer3@demo.local", "Minimarket Sejahtera", SystemRoles.CustomerId),
        new(Id(14), "customer4@demo.local", "Kedai Kopi Senja", SystemRoles.CustomerId),
        new(Id(15), "customer5@demo.local", "Toko Makmur Jaya", SystemRoles.CustomerId),
    ];

    private static Guid Id(int n) => new($"30000000-0000-0000-0000-{n:D12}");
}
