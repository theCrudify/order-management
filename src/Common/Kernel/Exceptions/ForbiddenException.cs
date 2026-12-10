namespace OrderManagement.SharedKernel.Exceptions;

/// <summary>The caller is known but lacks a permission. Maps to 403.</summary>
public sealed class ForbiddenException(string requiredPermission, string? message = null)
    : DomainException(ErrorCodes.Forbidden, message ?? "You do not have permission to perform this action.")
{
    public string RequiredPermission { get; } = requiredPermission;
}
