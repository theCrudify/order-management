using OrderManagement.SharedKernel;

namespace OrderManagement.Products.Domain;

public sealed class InsufficientStockException(Guid productId, int requested, int available)
    : DomainException(ErrorCodes.InsufficientStock, $"Stock for product '{productId}' is insufficient. Requested {requested}, available {available}.")
{
    public Guid ProductId { get; } = productId;

    public int Requested { get; } = requested;

    public int Available { get; } = available;
}
