using FluentValidation;
using OrderManagement.Contracts.Validation;

namespace OrderManagement.Contracts.Auth;

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(r => r.Token).NotEmpty().MaximumLength(200);
        RuleFor(r => r.NewPassword).StrongPassword();
    }
}
