using FluentValidation;

namespace OrderManagement.Contracts.Products;

internal static class ProductRules
{
    public const int NameMaxLength = 200;
    public const int MaxQuantity = 1_000_000;

    public static IRuleBuilderOptions<T, string> ValidProductName<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().MaximumLength(NameMaxLength);

    public static IRuleBuilderOptions<T, decimal> ValidPrice<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.GreaterThanOrEqualTo(0).PrecisionScale(18, 2, ignoreTrailingZeros: true);
}
