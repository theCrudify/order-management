using Microsoft.AspNetCore.Identity;
using OrderManagement.Identity.Application.Auth;
using OrderManagement.Identity.Domain;

namespace OrderManagement.Identity.Infrastructure.Security;

/// <summary>PBKDF2 via the ASP.NET Core Identity hasher (salted, versioned format).</summary>
internal sealed class IdentityPasswordHasher : IPasswordHasher
{
    private readonly PasswordHasher<User> _hasher = new();
    private readonly Lazy<string> _dummyHash;

    public IdentityPasswordHasher() => _dummyHash = new Lazy<string>(() => Hash("dummy-password-for-timing-only"));

    public string Hash(string password) => _hasher.HashPassword(null!, password);

    public bool Verify(string? passwordHash, string password)
    {
        if (passwordHash is null)
        {
            _hasher.VerifyHashedPassword(null!, _dummyHash.Value, password);
            return false;
        }

        return _hasher.VerifyHashedPassword(null!, passwordHash, password) != PasswordVerificationResult.Failed;
    }
}
