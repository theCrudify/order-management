using OrderManagement.Api.ErrorHandling;
using OrderManagement.Api.Filters;
using OrderManagement.Api.OpenApi;
using OrderManagement.Api.Security;
using OrderManagement.Common.Application.Idempotency;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Orders;
using OrderManagement.Orders.Application;
using OrderManagement.Orders.Domain;
using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Api.Endpoints;

public static class OrderEndpoints
{
    // One key stands for one status change of one order, whichever of the two endpoints is used.
    private const string StatusScope = "orders.status:{id}";

    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/orders").WithTags("Orders").WithStandardProblems().WithNoStore();

        group.MapPost("/", CreateAsync)
            .WithName("CreateOrder").WithSummary("Create an order; stock is reserved atomically")
            .RequireAnyPermission(Permissions.OrdersCreate, Permissions.OrdersCreateAny).WithValidation<CreateOrderRequest>()
            .WithIdempotency("orders.create", required: true)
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

        group.MapPatch("/{id:guid}/status", UpdateStatusAsync)
            .WithName("UpdateOrderStatus").WithSummary("Move an order to another status; the transition rules of the brief apply")
            .RequireAnyPermission(
                Permissions.OrdersStatusConfirm, Permissions.OrdersStatusShip, Permissions.OrdersStatusDeliver, Permissions.OrdersCancelOwn, Permissions.OrdersCancelAny)
            .WithValidation<UpdateOrderStatusRequest>().WithMetadata(new IfMatchHeaderMetadata())
            .WithIdempotency(StatusScope, required: false)
            .Produces<OrderResponse>().ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapPost("/{id:guid}/cancel", CancelAsync)
            .WithName("CancelOrder").WithSummary("Cancel a Pending or Confirmed order and return its stock; no body needed")
            .RequireAnyPermission(Permissions.OrdersCancelOwn, Permissions.OrdersCancelAny)
            .WithOptionalValidation<CancelOrderRequest>().WithMetadata(new IfMatchHeaderMetadata())
            .WithIdempotency(StatusScope, required: false)
            .Produces<OrderResponse>().ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        return app;
    }

    private static Task<IResult> CreateAsync(CreateOrderRequest request, OrderService orders, IdempotentExecutor executor, HttpContext http, CancellationToken ct) =>
        RunAsync(executor, http, request, StatusCodes.Status201Created, token => orders.CreateWithinTransactionAsync(request, token), ct);

    private static Task<IResult> UpdateStatusAsync(
        Guid id, UpdateOrderStatusRequest request, OrderService orders, IdempotentExecutor executor, HttpContext http, CancellationToken ct) =>
        WithIfMatchAsync(http, version => RunAsync(
            executor, http, request, StatusCodes.Status200OK,
            token => orders.ChangeStatusWithinTransactionAsync(id, Enum.Parse<OrderStatus>(request.Status, ignoreCase: true), version, request.Reason, token), ct));

    // Cancelling is the same status change as PATCH with "Cancelled"; only the shape of the request differs.
    private static Task<IResult> CancelAsync(
        Guid id, CancelOrderRequest? request, OrderService orders, IdempotentExecutor executor, HttpContext http, CancellationToken ct) =>
        WithIfMatchAsync(http, version => RunAsync(
            executor, http, request, StatusCodes.Status200OK,
            token => orders.ChangeStatusWithinTransactionAsync(id, OrderStatus.Cancelled, version, request?.Reason, token), ct));

    /// <summary>Runs an order change in one transaction, once per idempotency key, and writes the result with its ETag.</summary>
    private static async Task<IResult> RunAsync<TRequest>(
        IdempotentExecutor executor, HttpContext http, TRequest request, int statusCode, Func<CancellationToken, Task<OrderResponse>> change, CancellationToken ct)
    {
        var result = await executor.ExecuteAsync(
            http.GetIdempotencyContext(),
            request,
            async token =>
            {
                var order = await change(token);
                var location = statusCode == StatusCodes.Status201Created ? $"/orders/{order.Id}" : null;
                return new OperationResult<OrderResponse>(statusCode, order, order.Id, location, ETagHelper.Format(order.Version));
            },
            ct);
        return result.ToHttpResult(http);
    }

    private static Task<IResult> WithIfMatchAsync(HttpContext http, Func<int?, Task<IResult>> change) =>
        ETagHelper.TryParseVersion(http.Request.Headers.IfMatch, out var version)
            ? change(version)
            : Task.FromResult(Problems.Result(ExceptionProblemMapper.Validation(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["If-Match"] = ["If-Match must be an order version such as \"3\"."],
            })));

    internal static OrderResponse WithETag(HttpContext http, OrderResponse order)
    {
        http.Response.Headers.ETag = ETagHelper.Format(order.Version);
        return order;
    }
}
