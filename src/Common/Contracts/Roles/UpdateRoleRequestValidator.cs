using FluentValidation;

namespace OrderManagement.Contracts.Roles;

public sealed class UpdateRoleRequestValidator : AbstractValidator<UpdateRoleRequest>
{
    public UpdateRoleRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().Length(2, 50);
        RuleFor(r => r.Description).MaximumLength(200);
    }
}
