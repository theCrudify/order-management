using FluentValidation;
using OrderManagement.Contracts.Validation;

namespace OrderManagement.Contracts.Auth;

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.FullName).ValidFullName();
        RuleFor(r => r.Password).StrongPassword();
    }
}
