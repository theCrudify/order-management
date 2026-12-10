using FluentValidation;
using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Contracts.Validation;

internal static class PermissionRules
{
    public static IRuleBuilderOptions<T, IReadOnlyList<string>> KnownPermissions<T>(this IRuleBuilder<T, IReadOnlyList<string>> rule) =>
        rule.Must(codes => codes is null || codes.All(Permissions.Codes.Contains))
            .WithMessage("One or more permission codes are unknown.");
}
