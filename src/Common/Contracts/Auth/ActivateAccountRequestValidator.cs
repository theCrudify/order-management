using FluentValidation;
using OrderManagement.Contracts.Validation;

namespace OrderManagement.Contracts.Auth;

public sealed class ActivateAccountRequestValidator : AbstractValidator<ActivateAccountRequest>
{
    public ActivateAccountRequestValidator()
    {
        RuleFor(r => r.Token).NotEmpty().MaximumLength(200);
        RuleFor(r => r.Password).StrongPassword();
    }
}
