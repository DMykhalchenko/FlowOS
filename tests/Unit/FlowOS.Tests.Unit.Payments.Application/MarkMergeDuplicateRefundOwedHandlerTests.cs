using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #7486 layer 8d — «Повернути одну»: of the two payments a client merge left on one booking, the one settled LATER is owed back (owner 20.11), whatever kind each is.
public sealed class MarkMergeDuplicateRefundOwedHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly Order _order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "booking-1", 30000, "Хатха-йога", Now);
    private readonly List<Payment> _ledger = [];
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();

    public MarkMergeDuplicateRefundOwedHandlerTests()
    {
        _orders.FindAsync(_order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(_order);
        _payments.GetByOrderAsync(_order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(_ => _ledger.ToList());
    }

    private Payment Card(DateTimeOffset settledAt)
    {
        var payment = Payment.Create(Tenant, _order.Id, Client, $"order-{Guid.NewGuid():N}", 30000, "Хатха-йога", provider: PaymentProvider.Monobank);
        payment.MarkCompleted("callback", settledAt);
        _ledger.Add(payment);
        return payment;
    }

    private Payment Cash(DateTimeOffset settledAt)
    {
        var payment = Payment.Create(Tenant, _order.Id, Client, $"order-{Guid.NewGuid():N}", 30000, "Хатха-йога", SettlementKind.Cash);
        payment.Accept("cash", settledAt);
        _ledger.Add(payment);
        return payment;
    }

    private MarkMergeDuplicateRefundOwedHandler Handler() => new(_payments, _orders);

    private MarkMergeDuplicateRefundOwedCommand Command() => new(Tenant, ConnectionOwner.Studio(Tenant), _order.Id, Now);

    [Fact]
    public async Task OfTwoCards_TheOneSettledLater_IsOwedBack_ForTheMergeDuplicateReason()
    {
        var first = Card(Now.AddDays(-2));
        var second = Card(Now.AddDays(-1));

        var owed = await Handler().HandleAsync(Command(), CancellationToken.None);

        Assert.Same(second, owed);
        Assert.Equal(PaymentStatus.RefundOwed, second.Status);
        Assert.Equal(RefundOwedReason.MergeDuplicate, second.RefundReason);
        Assert.Equal(PaymentStatus.Completed, first.Status);
        await _payments.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #11684 — three cards on an order of one: the newest was already returned in full, the order is still over-settled, and the duplicate still to be returned is the newest one that has something left.
    [Fact]
    public async Task AChargeAlreadyReturnedInFull_IsNotPicked_TheNewestWithSomethingLeftIs()
    {
        var oldest = Card(Now.AddDays(-3));
        var middle = Card(Now.AddDays(-2));
        var newest = Card(Now.AddDays(-1));
        _ledger.Add(Payment.CreateRecordedRefund(Tenant, _order.Id, newest, newest.AmountKopecks, $"{newest.ProviderOrderRef}:refund:earlier", "host_recorded", "host-1", Now));

        var owed = await Handler().HandleAsync(Command(), CancellationToken.None);

        Assert.Same(middle, owed);
        Assert.Equal(PaymentStatus.Completed, newest.Status);
        Assert.Equal(PaymentStatus.Completed, oldest.Status);
    }

    [Fact]
    public async Task TheRuleHoldsAcrossKinds_ACashPaymentSettledAfterACard_IsTheDuplicate()
    {
        var card = Card(Now.AddDays(-2));
        var cash = Cash(Now.AddDays(-1));

        var owed = await Handler().HandleAsync(Command(), CancellationToken.None);

        Assert.Same(cash, owed);
        Assert.Equal(PaymentStatus.Completed, card.Status);
    }

    [Fact]
    public async Task TheOrderOfTheLedgerDoesNotDecide_OnlyWhenEachWasSettled()
    {
        var later = Card(Now.AddDays(-1));
        var earlier = Card(Now.AddDays(-3));
        _ledger.Reverse();

        var owed = await Handler().HandleAsync(Command(), CancellationToken.None);

        Assert.Same(later, owed);
        Assert.Equal(PaymentStatus.Completed, earlier.Status);
    }

    [Fact]
    public async Task APressRepeated_FindsTheRowAlreadyOwed_AndSavesNothingAgain()
    {
        Card(Now.AddDays(-2));
        var second = Card(Now.AddDays(-1));
        var handler = Handler();

        await handler.HandleAsync(Command(), CancellationToken.None);
        var again = await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.Same(second, again);
        await _payments.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnOrderPaidOnce_IsNotOverSettled_AndNothingIsMarked()
    {
        var only = Card(Now.AddDays(-1));
        _ledger.Add(Payment.CreateRecordedRefund(Tenant, _order.Id, only, 30000, "ref-1", "returned_by_host", "actor", Now));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(), CancellationToken.None));

        Assert.Equal("payment.order_not_over_settled", error.Message);
        Assert.Equal(PaymentStatus.Completed, only.Status);
        await _payments.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TakesTheOrderLockBeforeReadingTheLedger()
    {
        Card(Now.AddDays(-2));
        Card(Now.AddDays(-1));

        await Handler().HandleAsync(Command(), CancellationToken.None);

        Received.InOrder(() =>
        {
            _orders.LockOrderAsync(Tenant, _order.Id, Arg.Any<CancellationToken>());
            _payments.GetByOrderAsync(_order.Id, Tenant, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task AnotherStudio_CannotMarkThePayment()
    {
        Card(Now.AddDays(-2));
        var second = Card(Now.AddDays(-1));
        var stranger = TenantId.New();

        await Assert.ThrowsAnyAsync<InvalidOperationException>(() =>
            Handler().HandleAsync(new MarkMergeDuplicateRefundOwedCommand(Tenant, ConnectionOwner.Studio(stranger), _order.Id, Now), CancellationToken.None));

        Assert.Equal(PaymentStatus.Completed, second.Status);
    }
}
