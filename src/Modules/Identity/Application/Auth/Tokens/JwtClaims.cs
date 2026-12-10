namespace OrderManagement.Identity.Application.Auth.Tokens;

/// <summary>Claim names used in access tokens.</summary>
public static class JwtClaims
{
    public const string Subject = "sub";
    public const string Email = "email";
    public const string Name = "name";
    public const string Role = "role";
    public const string Permission = "perm";
    public const string TokenVersion = "ver";
    public const string SessionId = "sid";
    public const string TokenId = "jti";
}
