using FluentValidation;
using OrderManagement.Contracts.Validation;

namespace OrderManagement.Contracts.Users;

public sealed class UserQueryParametersValidator : AbstractValidator<UserQueryParameters>
{
    public UserQueryParametersValidator()
    {
        RuleFor(q => q.Page).ValidPage();
        RuleFor(q => q.PageSize).ValidPageSize();
        RuleFor(q => q.Search).MaximumLength(100);
        RuleFor(q => q.Role).MaximumLength(50);
    }
}
