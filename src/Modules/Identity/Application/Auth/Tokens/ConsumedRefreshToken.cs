
namespace OrderManagement.Identity.Application.Auth.Tokens;

public sealed record ConsumedRefreshToken(Guid UserId, Guid FamilyId);
