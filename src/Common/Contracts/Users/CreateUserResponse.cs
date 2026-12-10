namespace OrderManagement.Contracts.Users;

public sealed record CreateUserResponse(UserResponse User, OneTimeTokenResponse ActivationToken);
