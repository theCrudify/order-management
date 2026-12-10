using OrderManagement.SharedKernel.Exceptions;

namespace OrderManagement.Common.Application.Security;

public sealed class PermissionGuard(ICurrentUser currentUser) : IPermissionGuard
{
    public void Require(string permission)
    {
        if (!currentUser.HasPermission(permission))
        {
            throw new ForbiddenException(permission);
        }
    }

    public void RequireOwnOrAny(Guid ownerId, string ownPermission, string anyPermission)
    {
        if (!CanAccess(ownerId, ownPermission, anyPermission))
        {
            throw new ForbiddenException(currentUser.HasPermission(ownPermission) ? anyPermission : ownPermission);
        }
    }

    public bool CanAccess(Guid ownerId, string ownPermission, string anyPermission) =>
        currentUser.HasPermission(anyPermission) || (currentUser.HasPermission(ownPermission) && currentUser.Id == ownerId);
}
