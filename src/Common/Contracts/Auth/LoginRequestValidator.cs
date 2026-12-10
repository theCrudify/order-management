using FluentValidation;
using OrderManagement.Contracts.Validation;

namespace OrderManagement.Contracts.Auth;

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        // Deliberately loose: a login attempt must not reveal which password rules apply.
        RuleFor(r => r.Email).NotEmpty().MaximumLength(CommonRules.EmailMaxLength);
        RuleFor(r => r.Password).NotEmpty().MaximumLength(CommonRules.PasswordMaxLength);
    }
}
