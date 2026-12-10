using OrderManagement.Contracts.Roles;

namespace OrderManagement.Identity.Application.Roles;

public interface IPermissionRepository
{
    Task<IReadOnlyList<PermissionResponse>> ListAsync(CancellationToken cancellationToken);
}
