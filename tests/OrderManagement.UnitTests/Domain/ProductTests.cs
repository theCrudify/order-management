using OrderManagement.Products.Domain;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Domain;

public sealed class ProductTests
{
    private static readonly DateTimeOffset s_now = new(2026, 1, 15, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_SetsFields()
    {
        var product = Product.Create("  Kopi Arabica 1kg ", 15, 185000.005m, s_now);

        product.Id.ShouldNotBe(Guid.Empty);
        product.Name.ShouldBe("Kopi Arabica 1kg");
        product.StockQuantity.ShouldBe(15);
        product.Price.ShouldBe(185000.01m);
        product.Version.ShouldBe(1);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_RejectsBlankName(string name)
    {
        Should.Throw<ArgumentException>(() => Product.Create(name, 1, 1m, s_now));
    }

    [Fact]
    public void Create_RejectsNegativeStock()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Product.Create("Kopi", -1, 1m, s_now));
    }

    [Fact]
    public void Create_RejectsNegativePrice()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Product.Create("Kopi", 1, -0.01m, s_now));
    }

    [Fact]
    public void Create_RejectsNameLongerThan200()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Product.Create(new string('a', 201), 1, 1m, s_now));
    }
}
