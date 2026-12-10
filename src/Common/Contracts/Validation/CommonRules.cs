using FluentValidation;
using OrderManagement.SharedKernel;

namespace OrderManagement.Contracts.Validation;

/// <summary>Rules shared by several request validators, and by the frontend forms.</summary>
public static class CommonRules
{
    public const int EmailMaxLength = 254;
    public const int FullNameMinLength = 2;
    public const int FullNameMaxLength = 100;
    public const int PasswordMinLength = 10;
    public const int PasswordMaxLength = 100;

    public static IRuleBuilderOptions<T, string> ValidEmail<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().EmailAddress().MaximumLength(EmailMaxLength);

    public static IRuleBuilderOptions<T, string> ValidFullName<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().Length(FullNameMinLength, FullNameMaxLength);

    public static IRuleBuilderOptions<T, string> StrongPassword<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty()
            .Length(PasswordMinLength, PasswordMaxLength)
            .Must(p => p is not null && p.Any(char.IsUpper) && p.Any(char.IsLower) && p.Any(char.IsDigit))
            .WithMessage("Password must contain an upper-case letter, a lower-case letter and a digit.");

    public static IRuleBuilderOptions<T, int?> ValidPage<T>(this IRuleBuilder<T, int?> rule) =>
        rule.GreaterThanOrEqualTo(1);

    public static IRuleBuilderOptions<T, int?> ValidPageSize<T>(this IRuleBuilder<T, int?> rule) =>
        rule.InclusiveBetween(1, PageRequest.MaxPageSize);
}
