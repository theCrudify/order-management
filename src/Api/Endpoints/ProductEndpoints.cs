using System.Globalization;
using OrderManagement.Api.Filters;
using OrderManagement.Api.Security;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Products;
using OrderManagement.Products.Application;
using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Api.Endpoints;

/// <summary>Supporting endpoints for seeding, demos and the UI. The brief only asks for a simple Products table.</summary>
public static class ProductEndpoints
{
    public static IEndpointRouteBuilder MapProductEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/products").WithTags("Products").WithStandardProblems()
            .AddEndpointFilter(async (context, next) =>
            {
                // Stock must always be current: nothing between the client and the API may cache it.
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(context);
            });

        group.MapGet("/", ([AsParameters] ProductQueryParameters query, ProductService products, CancellationToken ct) => products.SearchAsync(query, ct))
            .WithName("ListProducts").WithSummary("List products, optionally filtered by name")
            .RequirePermission(Permissions.ProductsRead).WithValidation<ProductQueryParameters>().Produces<PagedResponse<ProductResponse>>();
        group.MapGet("/{id:guid}", async (Guid id, ProductService products, HttpContext http, CancellationToken ct) => WithETag(http, await products.GetAsync(id, ct)))
            .WithName("GetProduct").WithSummary("Get one product with its current stock")
            .RequirePermission(Permissions.ProductsRead).Produces<ProductResponse>().ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/", CreateAsync)
            .WithName("CreateProduct").WithSummary("Create a product")
            .RequirePermission(Permissions.ProductsManage).WithValidation<CreateProductRequest>()
            .Produces<ProductResponse>(StatusCodes.Status201Created).ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPut("/{id:guid}", async (Guid id, UpdateProductRequest request, ProductService products, HttpContext http, CancellationToken ct) =>
                WithETag(http, await products.UpdateAsync(id, request, ct)))
            .WithName("UpdateProduct").WithSummary("Change a product's name and price (never its stock)")
            .RequirePermission(Permissions.ProductsManage).WithValidation<UpdateProductRequest>()
            .Produces<ProductResponse>().ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPost("/{id:guid}/restock", async (Guid id, RestockProductRequest request, ProductService products, HttpContext http, CancellationToken ct) =>
                WithETag(http, await products.RestockAsync(id, request, ct)))
            .WithName("RestockProduct").WithSummary("Add stock to a product")
            .RequirePermission(Permissions.ProductsRestock).WithValidation<RestockProductRequest>()
            .Produces<ProductResponse>().ProducesProblem(StatusCodes.Status404NotFound);
        return app;
    }

    private static async Task<IResult> CreateAsync(CreateProductRequest request, ProductService products, HttpContext http, CancellationToken ct)
    {
        var created = WithETag(http, await products.CreateAsync(request, ct));
        return Results.Created($"/products/{created.Id}", created);
    }

    private static ProductResponse WithETag(HttpContext http, ProductResponse product)
    {
        http.Response.Headers.ETag = $"\"{product.Version.ToString(CultureInfo.InvariantCulture)}\"";
        return product;
    }
}
