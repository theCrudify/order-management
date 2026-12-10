
namespace OrderManagement.Common.Application.Security;

public interface IPermissionGuard
{
    /// <summary>Throws <see cref="ForbiddenException"/> unless the caller holds <paramref name="permission"/>.</summary>
    void Require(string permission);

    /// <summary>Throws unless the caller holds <paramref name="anyPermission"/>, or <paramref name="ownPermission"/> while being the owner.</summary>
    void RequireOwnOrAny(Guid ownerId, string ownPermission, string anyPermission);

    /// <summary>True when the caller may act on a resource of <paramref name="ownerId"/>: "any" always, "own" only for the owner.</summary>
    bool CanAccess(Guid ownerId, string ownPermission, string anyPermission);
}
