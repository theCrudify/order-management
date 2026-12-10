using FluentValidation;

namespace OrderManagement.Contracts.Products;

public sealed class UpdateProductRequestValidator : AbstractValidator<UpdateProductRequest>
{
    public UpdateProductRequestValidator()
    {
        RuleFor(r => r.Name).ValidProductName();
        RuleFor(r => r.Price).ValidPrice();
    }
}
