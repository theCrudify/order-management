using FluentValidation;
using OrderManagement.Contracts.Validation;

namespace OrderManagement.Contracts.Orders;

public sealed class OrderQueryParametersValidator : AbstractValidator<OrderQueryParameters>
{
    public OrderQueryParametersValidator()
    {
        RuleFor(q => q.Status)
            .Must(OrderStatuses.IsKnown).WithMessage($"Status must be one of: {string.Join(", ", OrderStatuses.All)}.")
            .When(q => q.Status is not null);
        RuleFor(q => q.CustomerId).NotEqual(Guid.Empty).When(q => q.CustomerId is not null);
        RuleFor(q => q.ToDate)
            .GreaterThanOrEqualTo(q => q.FromDate).WithMessage("toDate must not be earlier than fromDate.")
            .When(q => q.FromDate is not null && q.ToDate is not null);
        RuleFor(q => q.Page).ValidPage();
        RuleFor(q => q.PageSize).ValidPageSize();
        RuleFor(q => q.SortBy)
            .Must(field => OrderSort.Fields.Contains(field, StringComparer.OrdinalIgnoreCase))
            .WithMessage($"sortBy must be one of: {string.Join(", ", OrderSort.Fields)}.")
            .When(q => q.SortBy is not null);
        RuleFor(q => q.SortDir)
            .Must(direction => OrderSort.Directions.Contains(direction, StringComparer.OrdinalIgnoreCase))
            .WithMessage("sortDir must be asc or desc.")
            .When(q => q.SortDir is not null);
    }
}
