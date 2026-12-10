using FluentValidation;

namespace OrderManagement.Contracts.Orders;

public sealed class CancelOrderRequestValidator : AbstractValidator<CancelOrderRequest>
{
    public CancelOrderRequestValidator() => RuleFor(r => r.Reason).MaximumLength(UpdateOrderStatusRequestValidator.ReasonMaxLength);
}
