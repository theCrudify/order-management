using FluentValidation;
using OrderManagement.Contracts.Validation;

namespace OrderManagement.Contracts.Users;

public sealed class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserRequestValidator()
    {
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.FullName).ValidFullName();
        RuleFor(r => r.RoleIds).DistinctNonEmptyIds();
    }
}
