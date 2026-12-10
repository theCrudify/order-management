using OrderManagement.Common.Application.Security;

namespace OrderManagement.UnitTests.Security;

internal sealed class FakeCurrentUser(Guid id, params string[] permissions) : ICurrentUser
{
    public bool IsAuthenticated => true;

    public Guid Id { get; } = id;

    public string Name => "Fake";

    public Guid? SessionId => null;

    public IReadOnlyCollection<string> Roles => [];

    public IReadOnlyCollection<string> Permissions { get; } = permissions;

    public bool HasPermission(string permission) => Permissions.Contains(permission);
}
