using FluentValidation;

namespace OrderManagement.Contracts.Orders;

public sealed class CreateOrderRequestValidator : AbstractValidator<CreateOrderRequest>
{
    public const int MaxItems = 50;
    public const int MaxQuantity = 10_000;
    public const int AddressMinLength = 5;
    public const int AddressMaxLength = 500;

    public CreateOrderRequestValidator()
    {
        RuleFor(r => r.CustomerId).NotEmpty();
        RuleFor(r => r.Items).NotEmpty().WithMessage("An order needs at least one item.");
        RuleFor(r => r.Items)
            .Must(items => items.Count <= MaxItems).WithMessage($"An order can hold at most {MaxItems} items.")

            // Rejected rather than silently merged, so the client learns its cart is malformed.
            // The service still merges defensively before touching stock.
            .Must(items => items.Select(i => i.ProductId).Distinct().Count() == items.Count)
            .WithMessage("Each product may appear only once; combine quantities.")
            .When(r => r.Items is not null);
        RuleForEach(r => r.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.ProductId).NotEmpty();
            item.RuleFor(i => i.Quantity).InclusiveBetween(1, MaxQuantity);
        });
        RuleFor(r => r.ShippingAddress)
            .NotEmpty()
            .Must(address => address is null || address.Trim().Length is >= AddressMinLength and <= AddressMaxLength)
            .WithMessage($"Shipping address must be between {AddressMinLength} and {AddressMaxLength} characters.");
    }
}
