using Microsoft.Extensions.Logging;
using OrderManagement.Common.Application;
using OrderManagement.Common.Application.Security;
using OrderManagement.Contracts.Roles;
using OrderManagement.Identity.Application.Users;
using OrderManagement.Identity.Domain;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Exceptions;
using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Identity.Application.Roles;

/// <summary>Role administration. Roles are data; the permissions they bundle are defined in code.</summary>
public sealed partial class RoleService(
    IRoleRepository roles,
    IPermissionRepository permissions,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock,
    ILogger<RoleService> logger)
{
    public Task<IReadOnlyList<RoleResponse>> ListAsync(CancellationToken cancellationToken) => roles.ListAsync(cancellationToken);

    public Task<IReadOnlyList<PermissionResponse>> ListPermissionsAsync(CancellationToken cancellationToken) => permissions.ListAsync(cancellationToken);

    public async Task<RoleResponse> GetAsync(Guid id, CancellationToken cancellationToken) =>
        ToResponse(await roles.FindAsync(id, cancellationToken) ?? throw NotFound(id));

    public async Task<RoleResponse> CreateAsync(CreateRoleRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await EnsureNameIsFreeAsync(request.Name, exceptRoleId: null, cancellationToken);
        var codes = request.PermissionCodes ?? [];
        EnsureCanGrant(codes);

        var role = Role.Create(request.Name, request.Description, isSystem: false, clock.GetUtcNow());
        role.ReplacePermissions(codes);
        roles.Add(role);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToResponse(role);
    }

    public async Task<RoleResponse> UpdateAsync(Guid id, UpdateRoleRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var role = await roles.FindAsync(id, cancellationToken) ?? throw NotFound(id);
        EnsureNotSystem(role);
        await EnsureNameIsFreeAsync(request.Name, id, cancellationToken);

        role.Update(request.Name, request.Description);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToResponse(role);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var role = await roles.FindAsync(id, cancellationToken) ?? throw NotFound(id);
        EnsureNotSystem(role);
        if (await roles.IsInUseAsync(id, cancellationToken))
        {
            throw new BusinessRuleException(ErrorCodes.RoleInUse, "The role is still assigned to users.");
        }

        roles.Remove(role);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<RoleResponse> SetPermissionsAsync(Guid id, SetRolePermissionsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        var response = await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var role = await roles.FindAsync(id, ct) ?? throw NotFound(id);
                var current = role.Permissions.Select(p => p.PermissionCode).ToHashSet(StringComparer.Ordinal);
                EnsureCanGrant([.. request.PermissionCodes.Where(code => !current.Contains(code))]);
                if (id == SystemRoles.SuperAdminId && SystemRoles.SuperAdminProtectedPermissions.Except(request.PermissionCodes, StringComparer.Ordinal).Any())
                {
                    throw new BusinessRuleException(ErrorCodes.SuperAdminProtected, "The SuperAdmin role must keep the permissions to manage users and roles.");
                }

                role.ReplacePermissions(request.PermissionCodes);
                await unitOfWork.SaveChangesAsync(ct);

                // Everyone holding the role must pick up the change at once, not when their token expires.
                await users.InvalidateTokensForRoleAsync(id, now, ct);
                return ToResponse(role);
            },
            cancellationToken);

        LogRolePermissionsChanged(id, currentUser.Id);
        return response;
    }

    private static RoleResponse ToResponse(Role role) =>
        new(role.Id, role.Name, role.Description, role.IsSystem, [.. role.Permissions.Select(p => p.PermissionCode).Order(StringComparer.Ordinal)]);

    private static NotFoundException NotFound(Guid id) => new(ErrorCodes.RoleNotFound, "Role", id);

    private static void EnsureNotSystem(Role role)
    {
        if (role.IsSystem)
        {
            throw new BusinessRuleException(ErrorCodes.SystemRole, "Built-in roles cannot be renamed or deleted.");
        }
    }

    private async Task EnsureNameIsFreeAsync(string name, Guid? exceptRoleId, CancellationToken cancellationToken)
    {
        if (await roles.NameExistsAsync(name.Trim(), exceptRoleId, cancellationToken))
        {
            throw new DuplicateResourceException($"A role named '{name.Trim()}' already exists.");
        }
    }

    private void EnsureCanGrant(IReadOnlyList<string> permissionCodes)
    {
        if (currentUser.Roles.Contains(SystemRoles.SuperAdmin, StringComparer.Ordinal))
        {
            return;
        }

        if (permissionCodes.FirstOrDefault(code => !currentUser.HasPermission(code)) is { } missing)
        {
            throw new ForbiddenException(missing, "You cannot grant a permission you do not have yourself.");
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "RolePermissionsChanged {RoleId} {ByUserId}")]
    private partial void LogRolePermissionsChanged(Guid roleId, Guid byUserId);
}
