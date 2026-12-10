using OrderManagement.Orders.Domain;
using OrderManagement.SharedKernel;

namespace OrderManagement.Orders.Application;

/// <summary>A list query after validation and access rules have been applied.</summary>
public sealed record OrderSearch(
    OrderStatus? Status,
    Guid? CustomerId,
    DateTimeOffset? From,
    DateTimeOffset? ToExclusive,
    PageRequest Page,
    string SortBy,
    bool Descending);
