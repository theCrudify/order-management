using OrderManagement.Api.Filters;
using OrderManagement.Api.Security;
using OrderManagement.Contracts.Roles;
using OrderManagement.Identity.Application.Roles;
using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Api.Endpoints;

public static class RoleEndpoints
{
    public static IEndpointRouteBuilder MapRoleEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/permissions", (RoleService roles, CancellationToken ct) => roles.ListPermissionsAsync(ct))
            .WithTags("Roles").RequirePermission(Permissions.RolesRead).Produces<IReadOnlyList<PermissionResponse>>();

        var group = app.MapGroup("/roles").WithTags("Roles").WithStandardProblems();
        group.MapGet("/", (RoleService roles, CancellationToken ct) => roles.ListAsync(ct))
            .RequirePermission(Permissions.RolesRead).Produces<IReadOnlyList<RoleResponse>>();
        group.MapGet("/{id:guid}", (Guid id, RoleService roles, CancellationToken ct) => roles.GetAsync(id, ct))
            .RequirePermission(Permissions.RolesRead).Produces<RoleResponse>().ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", CreateAsync)
            .RequirePermission(Permissions.RolesManage).WithValidation<CreateRoleRequest>()
            .Produces<RoleResponse>(StatusCodes.Status201Created).ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPut("/{id:guid}", (Guid id, UpdateRoleRequest request, RoleService roles, CancellationToken ct) => roles.UpdateAsync(id, request, ct))
            .RequirePermission(Permissions.RolesManage).WithValidation<UpdateRoleRequest>()
            .Produces<RoleResponse>().ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequirePermission(Permissions.RolesManage)
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapPut("/{id:guid}/permissions", (Guid id, SetRolePermissionsRequest request, RoleService roles, CancellationToken ct) => roles.SetPermissionsAsync(id, request, ct))
            .RequirePermission(Permissions.RolesManage).WithValidation<SetRolePermissionsRequest>()
            .Produces<RoleResponse>().ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        return app;
    }

    private static async Task<IResult> CreateAsync(CreateRoleRequest request, RoleService roles, CancellationToken ct)
    {
        var created = await roles.CreateAsync(request, ct);
        return Results.Created($"/roles/{created.Id}", created);
    }

    private static async Task<IResult> DeleteAsync(Guid id, RoleService roles, CancellationToken ct)
    {
        await roles.DeleteAsync(id, ct);
        return Results.NoContent();
    }
}
