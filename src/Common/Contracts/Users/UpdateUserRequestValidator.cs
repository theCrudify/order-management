using FluentValidation;
using OrderManagement.Contracts.Validation;

namespace OrderManagement.Contracts.Users;

public sealed class UpdateUserRequestValidator : AbstractValidator<UpdateUserRequest>
{
    public UpdateUserRequestValidator()
    {
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.FullName).ValidFullName();
    }
}
