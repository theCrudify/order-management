namespace OrderManagement.Contracts.Users;

public sealed record UserQueryParameters(string? Role = null, bool? IsActive = null, string? Search = null, int? Page = null, int? PageSize = null);
