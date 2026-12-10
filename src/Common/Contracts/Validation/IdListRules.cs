using FluentValidation;

namespace OrderManagement.Contracts.Validation;

internal static class IdListRules
{
    public static IRuleBuilderOptions<T, IReadOnlyList<Guid>> DistinctNonEmptyIds<T>(this IRuleBuilder<T, IReadOnlyList<Guid>> rule) =>
        rule.NotEmpty()
            .Must(ids => ids is null || (ids.All(id => id != Guid.Empty) && ids.Distinct().Count() == ids.Count))
            .WithMessage("Role ids must be non-empty and unique.");
}
