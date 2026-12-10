using OrderManagement.SharedKernel;

namespace OrderManagement.Orders.Domain;

/// <summary>Order line. Product name and unit price are snapshots taken when the order was placed.</summary>
public sealed class OrderItem
{
    private OrderItem()
    {
    }

    public Guid Id { get; private set; }

    public Guid OrderId { get; internal set; }

    public Guid ProductId { get; private set; }

    public string ProductName { get; private set; } = string.Empty;

    public decimal UnitPrice { get; private set; }

    public int Quantity { get; private set; }

    public decimal LineTotal { get; private set; }

    public static OrderItem Create(Guid productId, string productName, decimal unitPrice, int quantity)
    {
        Guard.NotNegative(unitPrice);
        Guard.Positive(quantity);
        return new OrderItem
        {
            Id = Guid.CreateVersion7(),
            ProductId = Guard.NotEmpty(productId),
            ProductName = Guard.NotEmpty(productName),
            UnitPrice = Money.Round(unitPrice),
            Quantity = quantity,
            LineTotal = Money.Round(Money.Round(unitPrice) * quantity),
        };
    }
}
