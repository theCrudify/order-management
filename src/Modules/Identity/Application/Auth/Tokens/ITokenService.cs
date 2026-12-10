
namespace OrderManagement.Identity.Application.Auth.Tokens;

public interface ITokenService
{
    /// <summary>Signs a short-lived access token carrying the user's roles, permissions and token version.</summary>
    AccessToken CreateAccessToken(AccessProfile profile, Guid sessionId);
}
