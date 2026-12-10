using FluentValidation;

namespace OrderManagement.Contracts.Orders;

/// <summary>
/// Checks the shape only. Whether the transition is allowed is a business rule of the brief and answers
/// with 422, so "Pending" as a target is valid input here and rejected later.
/// </summary>
public sealed class UpdateOrderStatusRequestValidator : AbstractValidator<UpdateOrderStatusRequest>
{
    public const int ReasonMaxLength = 500;

    public UpdateOrderStatusRequestValidator()
    {
        RuleFor(r => r.Status)
            .NotEmpty()
            .Must(OrderStatuses.IsKnown).WithMessage($"Status must be one of: {string.Join(", ", OrderStatuses.All)}.");
        RuleFor(r => r.Reason).MaximumLength(ReasonMaxLength);
    }
}
