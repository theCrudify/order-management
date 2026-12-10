using OrderManagement.Api.Filters;
using OrderManagement.Api.Security;
using OrderManagement.Contracts.Common;
using OrderManagement.Contracts.Users;
using OrderManagement.Identity.Application.Users;
using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Api.Endpoints;

public static class UserEndpoints
{
    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/users").WithTags("Users").WithStandardProblems();

        group.MapGet("/", ([AsParameters] UserQueryParameters query, UserService users, CancellationToken ct) => users.SearchAsync(query, ct))
            .RequirePermission(Permissions.UsersRead).WithValidation<UserQueryParameters>().Produces<PagedResponse<UserResponse>>();
        group.MapGet("/{id:guid}", (Guid id, UserService users, CancellationToken ct) => users.GetAsync(id, ct))
            .RequirePermission(Permissions.UsersRead).Produces<UserResponse>().ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", CreateAsync)
            .RequirePermission(Permissions.UsersManage).WithValidation<CreateUserRequest>()
            .Produces<CreateUserResponse>(StatusCodes.Status201Created).ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPut("/{id:guid}", (Guid id, UpdateUserRequest request, UserService users, CancellationToken ct) => users.UpdateAsync(id, request, ct))
            .RequirePermission(Permissions.UsersManage).WithValidation<UpdateUserRequest>()
            .Produces<UserResponse>().ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPut("/{id:guid}/roles", (Guid id, SetUserRolesRequest request, UserService users, CancellationToken ct) => users.SetRolesAsync(id, request, ct))
            .RequirePermission(Permissions.UsersManage).WithValidation<SetUserRolesRequest>()
            .Produces<UserResponse>().ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapPost("/{id:guid}/deactivate", (Guid id, UserService users, CancellationToken ct) => users.SetActiveAsync(id, isActive: false, ct))
            .RequirePermission(Permissions.UsersManage)
            .Produces<UserResponse>().ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapPost("/{id:guid}/activate", (Guid id, UserService users, CancellationToken ct) => users.SetActiveAsync(id, isActive: true, ct))
            .RequirePermission(Permissions.UsersManage).Produces<UserResponse>().ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/{id:guid}/password-reset-token", IssueResetTokenAsync)
            .RequirePermission(Permissions.UsersManage)
            .Produces<OneTimeTokenResponse>(StatusCodes.Status201Created).ProducesProblem(StatusCodes.Status404NotFound);
        return app;
    }

    private static async Task<IResult> CreateAsync(CreateUserRequest request, UserService users, CancellationToken ct)
    {
        var created = await users.CreateAsync(request, ct);
        return Results.Created($"/users/{created.User.Id}", created);
    }

    private static async Task<IResult> IssueResetTokenAsync(Guid id, UserService users, CancellationToken ct) =>
        Results.Json(await users.IssuePasswordResetTokenAsync(id, ct), statusCode: StatusCodes.Status201Created);
}
