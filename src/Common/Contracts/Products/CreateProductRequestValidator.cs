using FluentValidation;

namespace OrderManagement.Contracts.Products;

public sealed class CreateProductRequestValidator : AbstractValidator<CreateProductRequest>
{
    public CreateProductRequestValidator()
    {
        RuleFor(r => r.Name).ValidProductName();
        RuleFor(r => r.StockQuantity).InclusiveBetween(0, ProductRules.MaxQuantity);
        RuleFor(r => r.Price).ValidPrice();
    }
}
