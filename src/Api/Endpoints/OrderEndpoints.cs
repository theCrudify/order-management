using OrderManagement.Api.ErrorHandling;
using OrderManagement.Api.Filters;
using OrderManagement.Api.OpenApi;
using OrderManagement.Api.Security;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Orders;
using OrderManagement.Orders.Application;
using OrderManagement.Orders.Domain;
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

        // TODO(iter-06): accept an optional Idempotency-Key on the two endpoints below.
        group.MapPatch("/{id:guid}/status", UpdateStatusAsync)
            .WithName("UpdateOrderStatus").WithSummary("Move an order to another status; the transition rules of the brief apply")
            .RequireAnyPermission(
                Permissions.OrdersStatusConfirm, Permissions.OrdersStatusShip, Permissions.OrdersStatusDeliver, Permissions.OrdersCancelOwn, Permissions.OrdersCancelAny)
            .WithValidation<UpdateOrderStatusRequest>().WithMetadata(new IfMatchHeaderMetadata())
            .Produces<OrderResponse>().ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapPost("/{id:guid}/cancel", CancelAsync)
            .WithName("CancelOrder").WithSummary("Cancel a Pending or Confirmed order and return its stock; no body needed")
            .RequireAnyPermission(Permissions.OrdersCancelOwn, Permissions.OrdersCancelAny)
            .WithOptionalValidation<CancelOrderRequest>().WithMetadata(new IfMatchHeaderMetadata())
            .Produces<OrderResponse>().ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        return app;
    }

    private static Task<IResult> UpdateStatusAsync(Guid id, UpdateOrderStatusRequest request, OrderService orders, HttpContext http, CancellationToken ct) =>
        WithIfMatchAsync(http, version => orders.ChangeStatusAsync(id, Enum.Parse<OrderStatus>(request.Status, ignoreCase: true), version, request.Reason, ct));

    private static Task<IResult> CancelAsync(Guid id, CancelOrderRequest? request, OrderService orders, HttpContext http, CancellationToken ct) =>
        WithIfMatchAsync(http, version => orders.CancelAsync(id, version, request?.Reason, ct));

    private static async Task<IResult> WithIfMatchAsync(HttpContext http, Func<int?, Task<OrderResponse>> change)
    {
        if (!ETagHelper.TryParseVersion(http.Request.Headers.IfMatch, out var version))
        {
            return Problems.Result(ExceptionProblemMapper.Validation(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["If-Match"] = ["If-Match must be an order version such as \"3\"."],
            }));
        }

        return Results.Ok(WithETag(http, await change(version)));
    }

    internal static OrderResponse WithETag(HttpContext http, OrderResponse order)
    {
        http.Response.Headers.ETag = ETagHelper.Format(order.Version);
        return order;
    }

    private static async Task<IResult> CreateAsync(CreateOrderRequest request, OrderService orders, HttpContext http, CancellationToken ct)
    {
        var created = WithETag(http, await orders.CreateAsync(request, ct));
        return Results.Created($"/orders/{created.Id}", created);
    }
}
