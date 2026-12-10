using FluentValidation;
using OrderManagement.Contracts.Validation;

namespace OrderManagement.Contracts.Roles;

public sealed class SetRolePermissionsRequestValidator : AbstractValidator<SetRolePermissionsRequest>
{
    public SetRolePermissionsRequestValidator() => RuleFor(r => r.PermissionCodes).NotNull().KnownPermissions();
}
