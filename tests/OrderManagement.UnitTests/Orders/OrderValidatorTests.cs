using OrderManagement.Contracts.Orders;
using OrderManagement.Orders.Domain;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Orders;

public sealed class OrderValidatorTests
{
    private static readonly Guid s_customer = Guid.NewGuid();
    private readonly CreateOrderRequestValidator _create = new();
    private readonly OrderQueryParametersValidator _query = new();

    [Fact]
    public void Create_AcceptsTheRequestOfTheBrief()
    {
        var request = new CreateOrderRequest(s_customer, [new(Guid.NewGuid(), 10)], "Jl. Contoh No. 1, Bandung");

        _create.Validate(request).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public void Create_LimitsTheNumberOfItems(int count, bool expected)
    {
        var items = Enumerable.Range(0, count).Select(_ => new CreateOrderItemRequest(Guid.NewGuid(), 1)).ToList();

        _create.Validate(new CreateOrderRequest(s_customer, items, "Jl. Contoh No. 1")).IsValid.ShouldBe(expected);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(1, true)]
    [InlineData(10_000, true)]
    [InlineData(10_001, false)]
    public void Create_LimitsQuantity_AndNamesTheItem(int quantity, bool expected)
    {
        var result = _create.Validate(new CreateOrderRequest(s_customer, [new(Guid.NewGuid(), 1), new(Guid.NewGuid(), quantity)], "Jl. Contoh No. 1"));

        result.IsValid.ShouldBe(expected);
        if (!expected)
        {
            result.Errors.ShouldHaveSingleItem().PropertyName.ShouldBe("Items[1].Quantity");
        }
    }

    [Fact]
    public void Create_RejectsMissingIdsNullItemsAndDuplicateProducts()
    {
        var product = Guid.NewGuid();

        _create.Validate(new CreateOrderRequest(Guid.Empty, [new(product, 1)], "Jl. Contoh No. 1")).IsValid.ShouldBeFalse();
        _create.Validate(new CreateOrderRequest(s_customer, [new(Guid.Empty, 1)], "Jl. Contoh No. 1")).IsValid.ShouldBeFalse();
        _create.Validate(new CreateOrderRequest(s_customer, null!, "Jl. Contoh No. 1")).IsValid.ShouldBeFalse();
        _create.Validate(new CreateOrderRequest(s_customer, [new(product, 1), new(product, 2)], "Jl. Contoh No. 1"))
            .Errors.ShouldHaveSingleItem().ErrorMessage.ShouldContain("only once");
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("      ", false)]
    [InlineData("Jl.1", false)]
    [InlineData("  Jl.1  ", false)]
    [InlineData("Jl. 1", true)]
    public void Create_NeedsARealShippingAddress(string? address, bool expected) =>
        _create.Validate(new CreateOrderRequest(s_customer, [new(Guid.NewGuid(), 1)], address!)).IsValid.ShouldBe(expected);

    [Theory]
    [InlineData(500, true)]
    [InlineData(501, false)]
    public void Create_LimitsShippingAddressLength(int length, bool expected) =>
        _create.Validate(new CreateOrderRequest(s_customer, [new(Guid.NewGuid(), 1)], new string('a', length))).IsValid.ShouldBe(expected);

    [Theory]
    [InlineData("Pending", true)]
    [InlineData("pending", true)]
    [InlineData("CANCELLED", true)]
    [InlineData("Unknown", false)]
    [InlineData("", false)]
    [InlineData("1", false)]
    public void Query_OnlyKnowsTheStatusesOfTheBrief(string status, bool expected) =>
        _query.Validate(new OrderQueryParameters(Status: status)).IsValid.ShouldBe(expected);

    [Fact]
    public void Query_ChecksDateOrderPagingAndSorting()
    {
        var day = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        _query.Validate(new OrderQueryParameters()).IsValid.ShouldBeTrue();
        _query.Validate(new OrderQueryParameters(FromDate: day, ToDate: day)).IsValid.ShouldBeTrue();
        _query.Validate(new OrderQueryParameters(FromDate: day.AddDays(1), ToDate: day)).IsValid.ShouldBeFalse();
        _query.Validate(new OrderQueryParameters(CustomerId: Guid.Empty)).IsValid.ShouldBeFalse();
        _query.Validate(new OrderQueryParameters(Page: 0)).IsValid.ShouldBeFalse();
        _query.Validate(new OrderQueryParameters(PageSize: 0)).IsValid.ShouldBeFalse();
        _query.Validate(new OrderQueryParameters(PageSize: 101)).IsValid.ShouldBeFalse();
        _query.Validate(new OrderQueryParameters(Page: 1, PageSize: 100, SortBy: "TotalAmount", SortDir: "ASC")).IsValid.ShouldBeTrue();
        _query.Validate(new OrderQueryParameters(SortBy: "shippingAddress")).IsValid.ShouldBeFalse();
        _query.Validate(new OrderQueryParameters(SortDir: "sideways")).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData("Shipped", null, true)]
    [InlineData("shipped", "Left the warehouse", true)]
    [InlineData("Pending", null, true)]
    [InlineData("Lost", null, false)]
    [InlineData("", null, false)]
    [InlineData(null, null, false)]
    public void UpdateStatus_ChecksTheShapeOnly_NotTheTransition(string? status, string? reason, bool expected) =>
        new UpdateOrderStatusRequestValidator().Validate(new UpdateOrderStatusRequest(status!, reason)).IsValid.ShouldBe(expected);

    [Theory]
    [InlineData(500, true)]
    [InlineData(501, false)]
    public void Reason_IsOptionalAndLimited(int length, bool expected)
    {
        new CancelOrderRequestValidator().Validate(new CancelOrderRequest()).IsValid.ShouldBeTrue();
        new CancelOrderRequestValidator().Validate(new CancelOrderRequest(new string('x', length))).IsValid.ShouldBe(expected);
        new UpdateOrderStatusRequestValidator().Validate(new UpdateOrderStatusRequest("Shipped", new string('x', length))).IsValid.ShouldBe(expected);
    }

    [Fact]
    public void ContractStatuses_AreExactlyTheDomainStatuses() =>
        OrderStatuses.All.ShouldBe(Enum.GetNames<OrderStatus>());
}
