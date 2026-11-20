using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #7486 / DEC-277 item 5, layer 8b — the settlement of the booking a client merge cancels as a duplicate moves onto the order of the booking that stays.
public sealed class PaymentMoveToOrderOnMergeTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private static Payment Cash(OrderId order)
    {
        var p = Payment.Create(Tenant, order, Client, $"manual:{Guid.NewGuid():N}", 30000, "Хатха-йога", SettlementKind.Cash);
        p.Accept("cash", Now);
        return p;
    }

    [Fact]
    public void MoveToOrderOnMerge_RepointsOnlyTheOrder_AndRaisesOneEvent()
    {
        var from = OrderId.New();
        var to = OrderId.New();
        var p = Cash(from);

        p.MoveToOrderOnMerge(to, Now);

        Assert.Equal(to, p.OrderId);
        Assert.Equal(PaymentStatus.Accepted, p.Status);
        Assert.Equal(30000, p.AmountKopecks);
        var moved = Assert.Single(p.DomainEvents.OfType<PaymentMovedToOrderOnMerge>());
        Assert.Equal(from, moved.PreviousOrderId);
        Assert.Equal(to, moved.NewOrderId);
    }

    [Fact]
    public void MoveToOrderOnMerge_IsIdempotentOnRepeat()
    {
        var to = OrderId.New();
        var p = Cash(OrderId.New());

        p.MoveToOrderOnMerge(to, Now);
        p.MoveToOrderOnMerge(to, Now);

        Assert.Single(p.DomainEvents.OfType<PaymentMovedToOrderOnMerge>());
    }

    [Fact]
    public void MoveToOrderOnMerge_RefusesARowThatHoldsNoSettledMoney()
    {
        var pending = Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", 30000, "Хатха-йога");

        var ex = Assert.Throws<InvalidOperationException>(() => pending.MoveToOrderOnMerge(OrderId.New(), Now));

        Assert.Equal("payment.move_requires_settled_money", ex.Message);
    }
}
