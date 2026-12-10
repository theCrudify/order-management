using OrderManagement.Orders.Domain;
using OrderManagement.SharedKernel;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Domain;

public sealed class OrderTests
{
    private static readonly DateTimeOffset s_now = new(2026, 1, 15, 8, 0, 0, TimeSpan.Zero);
    private static readonly ActorRef s_admin = new(Guid.NewGuid(), "Admin One");

    private static Order NewOrder() => Order.Create(
        Guid.NewGuid(),
        "Jl. Contoh No. 1, Bandung",
        [
            OrderItem.Create(Guid.NewGuid(), "Kopi", 185000.00m, 2),
            OrderItem.Create(Guid.NewGuid(), "Gula", 17500.50m, 3),
        ],
        ActorRef.System,
        s_now);

    [Fact]
    public void Create_StartsPendingWithTotalAndInitialHistory()
    {
        var order = NewOrder();

        order.Status.ShouldBe(OrderStatus.Pending);
        order.Version.ShouldBe(1);
        order.TotalAmount.ShouldBe(422501.50m);
        order.Items.Count.ShouldBe(2);
        order.Items.ShouldAllBe(i => i.OrderId == order.Id);
        order.CreatedAt.ShouldBe(s_now);
        var history = order.StatusHistory.ShouldHaveSingleItem();
        history.FromStatus.ShouldBeNull();
        history.ToStatus.ShouldBe(OrderStatus.Pending);
        history.ChangedBy.ShouldBe("system");
    }

    [Fact]
    public void Create_RejectsEmptyItems()
    {
        Should.Throw<ArgumentException>(() => Order.Create(Guid.NewGuid(), "Jl. A", [], ActorRef.System, s_now));
    }

    [Fact]
    public void Create_RejectsDuplicateProducts()
    {
        var productId = Guid.NewGuid();
        var items = new[] { OrderItem.Create(productId, "Kopi", 1m, 1), OrderItem.Create(productId, "Kopi", 1m, 2) };

        Should.Throw<ArgumentException>(() => Order.Create(Guid.NewGuid(), "Jl. A", items, ActorRef.System, s_now));
    }

    [Fact]
    public void Create_RejectsAddressLongerThan500()
    {
        var items = new[] { OrderItem.Create(Guid.NewGuid(), "Kopi", 1m, 1) };

        Should.Throw<ArgumentOutOfRangeException>(() => Order.Create(Guid.NewGuid(), new string('a', 501), items, ActorRef.System, s_now));
    }

    [Fact]
    public void ChangeStatus_Valid_UpdatesStatusVersionAndHistory()
    {
        var order = NewOrder();
        var later = s_now.AddMinutes(5);

        order.ChangeStatus(OrderStatus.Confirmed, s_admin, reason: null, later);

        order.Status.ShouldBe(OrderStatus.Confirmed);
        order.Version.ShouldBe(2);
        order.UpdatedAt.ShouldBe(later);
        order.CancelledAt.ShouldBeNull();
        order.StatusHistory.Count.ShouldBe(2);
        var last = order.StatusHistory[^1];
        last.FromStatus.ShouldBe(OrderStatus.Pending);
        last.ToStatus.ShouldBe(OrderStatus.Confirmed);
        last.ChangedByUserId.ShouldBe(s_admin.UserId);
        last.ChangedBy.ShouldBe("Admin One");
    }

    [Fact]
    public void ChangeStatus_Invalid_ThrowsAndLeavesOrderUntouched()
    {
        var order = NewOrder();

        var ex = Should.Throw<InvalidStatusTransitionException>(() => order.ChangeStatus(OrderStatus.Delivered, s_admin, null, s_now));

        ex.ErrorCode.ShouldBe(ErrorCodes.InvalidStatusTransition);
        order.Status.ShouldBe(OrderStatus.Pending);
        order.Version.ShouldBe(1);
        order.StatusHistory.Count.ShouldBe(1);
    }

    [Fact]
    public void ChangeStatus_Cancelled_SetsCancelFields()
    {
        var order = NewOrder();
        var later = s_now.AddHours(1);

        order.ChangeStatus(OrderStatus.Cancelled, s_admin, "Customer request", later);

        order.Status.ShouldBe(OrderStatus.Cancelled);
        order.CancelledAt.ShouldBe(later);
        order.CancelReason.ShouldBe("Customer request");
    }

    [Fact]
    public void ChangeStatus_CancelAfterShipped_ThrowsNotCancellable()
    {
        var order = NewOrder();
        order.ChangeStatus(OrderStatus.Confirmed, s_admin, null, s_now);
        order.ChangeStatus(OrderStatus.Shipped, s_admin, null, s_now);

        var ex = Should.Throw<OrderNotCancellableException>(() => order.ChangeStatus(OrderStatus.Cancelled, s_admin, null, s_now));

        ex.ErrorCode.ShouldBe(ErrorCodes.OrderNotCancellable);
        order.Status.ShouldBe(OrderStatus.Shipped);
    }

    [Fact]
    public void DisplayNumber_IsZeroPadded()
    {
        NewOrder().DisplayNumber.ShouldBe("ORD-000000");
    }
}
