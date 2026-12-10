using OrderManagement.Orders.Domain;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Domain;

public sealed class OrderStatusTransitionsTests
{
    // Written out independently of the production table, straight from the requirement text.
    private static readonly HashSet<(OrderStatus From, OrderStatus To)> s_valid =
    [
        (OrderStatus.Pending, OrderStatus.Confirmed),
        (OrderStatus.Pending, OrderStatus.Cancelled),
        (OrderStatus.Confirmed, OrderStatus.Shipped),
        (OrderStatus.Confirmed, OrderStatus.Cancelled),
        (OrderStatus.Shipped, OrderStatus.Delivered),
    ];

    public static TheoryData<OrderStatus, OrderStatus, bool> AllCombinations()
    {
        var data = new TheoryData<OrderStatus, OrderStatus, bool>();
        foreach (var from in Enum.GetValues<OrderStatus>())
        {
            foreach (var to in Enum.GetValues<OrderStatus>())
            {
                data.Add(from, to, s_valid.Contains((from, to)));
            }
        }

        return data;
    }

    [Fact]
    public void AllCombinations_Covers25Pairs() => AllCombinations().Count.ShouldBe(25);

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void CanTransition_MatchesRequirement(OrderStatus from, OrderStatus to, bool expected)
    {
        OrderStatusTransitions.CanTransition(from, to).ShouldBe(expected);
    }

    [Theory]
    [InlineData(OrderStatus.Pending, false)]
    [InlineData(OrderStatus.Confirmed, false)]
    [InlineData(OrderStatus.Shipped, false)]
    [InlineData(OrderStatus.Delivered, true)]
    [InlineData(OrderStatus.Cancelled, true)]
    public void IsTerminal_OnlyDeliveredAndCancelled(OrderStatus status, bool expected)
    {
        OrderStatusTransitions.IsTerminal(status).ShouldBe(expected);
    }

    [Theory]
    [InlineData(OrderStatus.Pending, true)]
    [InlineData(OrderStatus.Confirmed, true)]
    [InlineData(OrderStatus.Shipped, false)]
    [InlineData(OrderStatus.Delivered, false)]
    [InlineData(OrderStatus.Cancelled, false)]
    public void IsCancellable_OnlyPendingAndConfirmed(OrderStatus status, bool expected)
    {
        OrderStatusTransitions.IsCancellable(status).ShouldBe(expected);
    }
}
