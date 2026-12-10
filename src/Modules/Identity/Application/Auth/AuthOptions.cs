namespace OrderManagement.Identity.Application.Auth;

public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public bool AllowSelfRegistration { get; set; } = true;

    /// <summary>Checks the token version on every request so revoked access stops immediately (one primary-key lookup).</summary>
    public bool ValidateTokenVersion { get; set; } = true;

    public int MaxFailedLogins { get; set; } = 5;

    public int LockoutMinutes { get; set; } = 15;

    /// <summary>A refresh token replayed within this window is treated as a double click, not as theft.</summary>
    public int RefreshReuseGraceSeconds { get; set; } = 10;

    public int PasswordResetMinutes { get; set; } = 30;

    public int ActivationHours { get; set; } = 72;
}
