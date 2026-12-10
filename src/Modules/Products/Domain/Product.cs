using OrderManagement.SharedKernel;

namespace OrderManagement.Products.Domain;

/// <summary>
/// Simple product row. Stock is deliberately read-only here: it only ever changes through
/// atomic SQL in the stock ledger, never through load-modify-save.
/// </summary>
public sealed class Product
{
    public const int NameMaxLength = 200;

    private Product()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public int StockQuantity { get; private set; }

    public decimal Price { get; private set; }

    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Product Create(string name, int stockQuantity, decimal price, DateTimeOffset now)
    {
        return new Product
        {
            Id = Guid.CreateVersion7(now),
            Name = Guard.MaxLength(Guard.NotEmpty(name), NameMaxLength, nameof(name)),
            StockQuantity = Guard.NotNegative(stockQuantity),
            Price = Money.Round(Guard.NotNegative(price)),
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }
}
