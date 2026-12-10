using FluentValidation;

namespace OrderManagement.Contracts.Products;

public sealed class RestockProductRequestValidator : AbstractValidator<RestockProductRequest>
{
    public RestockProductRequestValidator() => RuleFor(r => r.Quantity).InclusiveBetween(1, ProductRules.MaxQuantity);
}
