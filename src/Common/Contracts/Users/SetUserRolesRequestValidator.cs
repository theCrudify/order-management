using FluentValidation;
using OrderManagement.Contracts.Validation;

namespace OrderManagement.Contracts.Users;

public sealed class SetUserRolesRequestValidator : AbstractValidator<SetUserRolesRequest>
{
    public SetUserRolesRequestValidator() => RuleFor(r => r.RoleIds).DistinctNonEmptyIds();
}
