using OrderManagement.Contracts.Products;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Products;

public sealed class ProductValidatorTests
{
    [Theory]
    [InlineData("Beras", 0, "0", true)]
    [InlineData("Beras", 1_000_000, "12500.50", true)]
    [InlineData("Beras", 5, "10.10", true)]
    [InlineData("", 5, "10", false)]
    [InlineData("   ", 5, "10", false)]
    [InlineData("Beras", -1, "10", false)]
    [InlineData("Beras", 1_000_001, "10", false)]
    [InlineData("Beras", 5, "-0.01", false)]
    [InlineData("Beras", 5, "10.123", false)]
    public void Create_ChecksNameStockAndPrice(string name, int stock, string price, bool expected)
    {
        var parsed = decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture);

        new CreateProductRequestValidator().Validate(new CreateProductRequest(name, stock, parsed)).IsValid.ShouldBe(expected);
        new UpdateProductRequestValidator().Validate(new UpdateProductRequest(name, parsed)).IsValid.ShouldBe(expected || stock is < 0 or > 1_000_000);
    }

    [Fact]
    public void Name_AllowsExactly200Characters()
    {
        var validator = new CreateProductRequestValidator();

        validator.Validate(new CreateProductRequest(new string('a', 200), 1, 1m)).IsValid.ShouldBeTrue();
        validator.Validate(new CreateProductRequest(new string('a', 201), 1, 1m)).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(1_000_000, true)]
    [InlineData(0, false)]
    [InlineData(-5, false)]
    [InlineData(1_000_001, false)]
    public void Restock_NeedsAPositiveQuantity(int quantity, bool expected) =>
        new RestockProductRequestValidator().Validate(new RestockProductRequest(quantity)).IsValid.ShouldBe(expected);

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(1, 100, true)]
    [InlineData(0, 20, false)]
    [InlineData(1, 101, false)]
    [InlineData(1, 0, false)]
    public void Query_LimitsPaging(int? page, int? pageSize, bool expected)
    {
        var validator = new ProductQueryParametersValidator();

        validator.Validate(new ProductQueryParameters(Page: page, PageSize: pageSize)).IsValid.ShouldBe(expected);
        validator.Validate(new ProductQueryParameters(Name: new string('a', 201))).IsValid.ShouldBeFalse();
    }
}
