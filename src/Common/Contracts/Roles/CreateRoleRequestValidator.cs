using FluentValidation;
using OrderManagement.Contracts.Validation;

namespace OrderManagement.Contracts.Roles;

public sealed class CreateRoleRequestValidator : AbstractValidator<CreateRoleRequest>
{
    public CreateRoleRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().Length(2, 50);
        RuleFor(r => r.Description).MaximumLength(200);
        RuleFor(r => r.PermissionCodes!).KnownPermissions().When(r => r.PermissionCodes is not null);
    }
}
