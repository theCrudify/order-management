using FluentValidation;
using OrderManagement.Contracts.Validation;

namespace OrderManagement.Contracts.Auth;

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(r => r.CurrentPassword).NotEmpty();
        RuleFor(r => r.NewPassword).StrongPassword();
    }
}
