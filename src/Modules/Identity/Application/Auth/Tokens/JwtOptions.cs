namespace OrderManagement.Identity.Application.Auth.Tokens;

public sealed class JwtOptions
{
    public const string SectionName = "Auth:Jwt";
    public const int MinimumKeyBytes = 32;

    public string Issuer { get; set; } = "order-management";

    public string Audience { get; set; } = "order-management-clients";

    /// <summary>Only ever supplied through environment variables or user-secrets.</summary>
    public string SigningKey { get; set; } = string.Empty;

    /// <summary>Keys still accepted for validation after a rotation.</summary>
    public IList<string> PreviousSigningKeys { get; } = [];

    public int AccessTokenMinutes { get; set; } = 15;

    public int RefreshTokenDays { get; set; } = 7;
}
