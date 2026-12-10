
namespace OrderManagement.Identity.Application.Auth;

public interface IPasswordHasher
{
    string Hash(string password);

    /// <summary>Always spends the time of a real verification, even when <paramref name="passwordHash"/> is null.</summary>
    bool Verify(string? passwordHash, string password);
}
