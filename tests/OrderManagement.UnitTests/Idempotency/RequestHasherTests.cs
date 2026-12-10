using OrderManagement.Common.Application.Idempotency;
using OrderManagement.Contracts.Orders;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Idempotency;

public sealed class RequestHasherTests
{
    private const string Scope = "orders.create:user-1";
    private static readonly Guid s_customer = Guid.NewGuid();
    private static readonly Guid s_first = Guid.NewGuid();
    private static readonly Guid s_second = Guid.NewGuid();

    private static CreateOrderItemRequest Item(Guid productId, int quantity) => new(productId, quantity);

    private static CreateOrderRequest Order(string address, params CreateOrderItemRequest[] items) => new(s_customer, items, address);

    [Fact]
    public void SameRequest_SameHash_Of64LowercaseHexCharacters()
    {
        var hash = RequestHasher.Compute(Scope, Order("Jl. Contoh No. 1", Item(s_first, 1)));

        hash.ShouldBe(RequestHasher.Compute(Scope, Order("Jl. Contoh No. 1", Item(s_first, 1))));
        hash.ShouldMatch("^[0-9a-f]{64}$");
    }

    [Fact]
    public void ItemOrderAndSurroundingWhitespace_DoNotMatter()
    {
        var hash = RequestHasher.Compute(Scope, Order("Jl. Contoh No. 1", Item(s_first, 1), Item(s_second, 2)));

        RequestHasher.Compute(Scope, Order("  Jl. Contoh No. 1 ", Item(s_second, 2), Item(s_first, 1))).ShouldBe(hash);
    }

    [Fact]
    public void AnyRealDifference_ChangesTheHash()
    {
        var hash = RequestHasher.Compute(Scope, Order("Jl. Contoh No. 1", Item(s_first, 1), Item(s_second, 2)));

        RequestHasher.Compute(Scope, Order("Jl. Contoh No. 1", Item(s_first, 2), Item(s_second, 2))).ShouldNotBe(hash);
        RequestHasher.Compute(Scope, Order("Jl. Contoh No. 1", Item(s_first, 2), Item(s_second, 1))).ShouldNotBe(hash);
        RequestHasher.Compute(Scope, Order("Jl. Contoh No. 2", Item(s_first, 1), Item(s_second, 2))).ShouldNotBe(hash);
        RequestHasher.Compute(Scope, Order("Jl. Contoh No. 1", Item(s_first, 1))).ShouldNotBe(hash);
        RequestHasher.Compute("orders.create:user-2", Order("Jl. Contoh No. 1", Item(s_first, 1), Item(s_second, 2))).ShouldNotBe(hash);
    }

    [Fact]
    public void MissingBody_IsHashedToo()
    {
        var none = RequestHasher.Compute<CancelOrderRequest?>("orders.status:1:user-1", null);

        none.ShouldBe(RequestHasher.Compute<CancelOrderRequest?>("orders.status:1:user-1", null));
        none.ShouldNotBe(RequestHasher.Compute<CancelOrderRequest?>("orders.status:1:user-1", new CancelOrderRequest("Changed my mind")));
    }
}
