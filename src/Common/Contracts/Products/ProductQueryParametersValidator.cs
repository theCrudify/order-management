using FluentValidation;
using OrderManagement.Contracts.Validation;

namespace OrderManagement.Contracts.Products;

public sealed class ProductQueryParametersValidator : AbstractValidator<ProductQueryParameters>
{
    public ProductQueryParametersValidator()
    {
        RuleFor(q => q.Name).MaximumLength(ProductRules.NameMaxLength);
        RuleFor(q => q.Page).ValidPage();
        RuleFor(q => q.PageSize).ValidPageSize();
    }
}
