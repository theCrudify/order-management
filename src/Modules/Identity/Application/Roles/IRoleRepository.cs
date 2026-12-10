using OrderManagement.Contracts.Roles;
using OrderManagement.Identity.Domain;

namespace OrderManagement.Identity.Application.Roles;

public interface IRoleRepository
{
    Task<Role?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Role>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    Task<IReadOnlyList<RoleResponse>> ListAsync(CancellationToken cancellationToken);

    Task<bool> NameExistsAsync(string name, Guid? exceptRoleId, CancellationToken cancellationToken);

    Task<bool> IsInUseAsync(Guid roleId, CancellationToken cancellationToken);

    void Add(Role role);

    void Remove(Role role);
}
