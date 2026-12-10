namespace OrderManagement.SharedKernel.Security;

/// <summary>Built-in roles. They cannot be renamed or deleted; their permissions are only the starting set.</summary>
public static class SystemRoles
{
    public const string Customer = "Customer";
    public const string Admin = "Admin";
    public const string Warehouse = "Warehouse";
    public const string SuperAdmin = "SuperAdmin";

    public static readonly Guid CustomerId = new("20000000-0000-0000-0000-000000000001");
    public static readonly Guid AdminId = new("20000000-0000-0000-0000-000000000002");
    public static readonly Guid WarehouseId = new("20000000-0000-0000-0000-000000000003");
    public static readonly Guid SuperAdminId = new("20000000-0000-0000-0000-000000000004");

    /// <summary>The SuperAdmin role can never lose these, otherwise nobody could repair access again.</summary>
    public static IReadOnlyList<string> SuperAdminProtectedPermissions { get; } = [Permissions.RolesManage, Permissions.UsersManage];

    public static IReadOnlyList<SystemRoleDefinition> All { get; } =
    [
        new(CustomerId, Customer, "Places and follows their own orders",
            [Permissions.OrdersCreate, Permissions.OrdersReadOwn, Permissions.OrdersCancelOwn, Permissions.ProductsRead]),
        new(AdminId, Admin, "Handles orders of every customer",
        [
            Permissions.OrdersCreateAny, Permissions.OrdersReadAll, Permissions.OrdersCancelAny, Permissions.OrdersStatusConfirm,
            Permissions.OrdersStatusShip, Permissions.OrdersStatusDeliver, Permissions.ProductsRead, Permissions.UsersRead,
        ]),
        new(WarehouseId, Warehouse, "Ships orders and keeps stock",
        [
            Permissions.OrdersReadAll, Permissions.OrdersStatusShip, Permissions.OrdersStatusDeliver,
            Permissions.ProductsRead, Permissions.ProductsManage, Permissions.ProductsRestock,
        ]),
        new(SuperAdminId, SuperAdmin, "Full access, including users and roles", [.. Permissions.All.Select(p => p.Code)]),
    ];
}
