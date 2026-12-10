using System.Globalization;
using OrderManagement.Api.Filters;
using OrderManagement.Api.Security;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Orders;
using OrderManagement.Orders.Application;
using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Api.Endpoints;

public static class OrderEndpoints
{
    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/orders").WithTags("Orders").WithStandardProblems().WithNoStore();

        // TODO(iter-06): require the Idempotency-Key header here.
        group.MapPost("/", CreateAsync)
            .WithName("CreateOrder").WithSummary("Create an order; stock is reserved atomically")
            .RequireAnyPermission(Permissions.OrdersCreate, Permissions.OrdersCreateAny).WithValidation<CreateOrderRequest>()
            .Produces<OrderResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapGet("/{id:guid}", async (Guid id, OrderService orders, HttpContext http, CancellationToken ct) => WithETag(http, await orders.GetAsync(id, ct)))
            .WithName("GetOrder").WithSummary("Get an order by id")
            .RequireAnyPermission(Permissions.OrdersReadOwn, Permissions.OrdersReadAll)
            .Produces<OrderResponse>().ProducesProblem(StatusCodes.Status404NotFound);
        group.MapGet("/", ([AsParameters] OrderQueryParameters query, OrderService orders, CancellationToken ct) => orders.SearchAsync(query, ct))
            .WithName("ListOrders").WithSummary("List orders filtered by status, customerId and date range, with paging")
            .RequireAnyPermission(Permissions.OrdersReadOwn, Permissions.OrdersReadAll).WithValidation<OrderQueryParameters>()
            .Produces<PagedResponse<OrderListItemResponse>>();
        group.MapGet("/{id:guid}/history", (Guid id, OrderService orders, CancellationToken ct) => orders.GetHistoryAsync(id, ct))
            .WithName("GetOrderHistory").WithSummary("Status changes of an order, oldest first")
            .RequireAnyPermission(Permissions.OrdersReadOwn, Permissions.OrdersReadAll)
            .Produces<IReadOnlyList<OrderStatusHistoryResponse>>().ProducesProblem(StatusCodes.Status404NotFound);
        return app;
    }

    internal static OrderResponse WithETag(HttpContext http, OrderResponse order)
    {
        http.Response.Headers.ETag = $"\"{order.Version.ToString(CultureInfo.InvariantCulture)}\"";
        return order;
    }

    private static async Task<IResult> CreateAsync(CreateOrderRequest request, OrderService orders, HttpContext http, CancellationToken ct)
    {
        var created = WithETag(http, await orders.CreateAsync(request, ct));
        return Results.Created($"/orders/{created.Id}", created);
    }
}
