namespace OrderManagement.SharedKernel.Security;

/// <summary>
/// Every permission the system knows. Code checks these, never role names, so roles can be
/// reshaped through the API without a deployment. The database table is synchronised from <see cref="All"/>.
/// </summary>
public static class Permissions
{
    public const string OrdersCreate = "orders.create";
    public const string OrdersCreateAny = "orders.create.any";
    public const string OrdersReadOwn = "orders.read.own";
    public const string OrdersReadAll = "orders.read.all";
    public const string OrdersCancelOwn = "orders.cancel.own";
    public const string OrdersCancelAny = "orders.cancel.any";
    public const string OrdersStatusConfirm = "orders.status.confirm";
    public const string OrdersStatusShip = "orders.status.ship";
    public const string OrdersStatusDeliver = "orders.status.deliver";
    public const string ProductsRead = "products.read";
    public const string ProductsManage = "products.manage";
    public const string ProductsRestock = "products.restock";
    public const string UsersRead = "users.read";
    public const string UsersManage = "users.manage";
    public const string RolesRead = "roles.read";
    public const string RolesManage = "roles.manage";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(OrdersCreate, "Create an order for yourself", "Orders"),
        new(OrdersCreateAny, "Create an order on behalf of any customer", "Orders"),
        new(OrdersReadOwn, "View your own orders", "Orders"),
        new(OrdersReadAll, "View all orders", "Orders"),
        new(OrdersCancelOwn, "Cancel your own orders", "Orders"),
        new(OrdersCancelAny, "Cancel any order", "Orders"),
        new(OrdersStatusConfirm, "Change an order to Confirmed", "Orders"),
        new(OrdersStatusShip, "Change an order to Shipped", "Orders"),
        new(OrdersStatusDeliver, "Change an order to Delivered", "Orders"),
        new(ProductsRead, "View products and stock", "Products"),
        new(ProductsManage, "Create and edit products", "Products"),
        new(ProductsRestock, "Add stock to a product", "Products"),
        new(UsersRead, "View users", "Users"),
        new(UsersManage, "Create, edit, activate and assign roles to users", "Users"),
        new(RolesRead, "View roles and permissions", "Roles"),
        new(RolesManage, "Create, edit and delete roles", "Roles"),
    ];

    public static IReadOnlySet<string> Codes { get; } = All.Select(p => p.Code).ToHashSet(StringComparer.Ordinal);
}
