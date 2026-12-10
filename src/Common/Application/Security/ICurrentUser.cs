
namespace OrderManagement.Common.Application.Security;

/// <summary>The signed-in caller, read from the access token. Services never touch HTTP types.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    Guid Id { get; }

    string Name { get; }

    /// <summary>The refresh-token family this access token belongs to.</summary>
    Guid? SessionId { get; }

    IReadOnlyCollection<string> Roles { get; }

    IReadOnlyCollection<string> Permissions { get; }

    bool HasPermission(string permission);
}
