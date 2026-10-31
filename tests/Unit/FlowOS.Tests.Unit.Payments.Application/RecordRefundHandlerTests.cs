using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #5883 — the host returns an over-settled order's excess away from FlowOS and records it. The order
// owed 30000; a completed online charge took 50000 (#5880), so 20000 is the credit.
public sealed class RecordRefundHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());

    private readonly Order _order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "booking-1", 30000, "Хатха-йога", DateTimeOffset.UtcNow);
    private readonly List<Payment> _ledger = [];
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();

    public RecordRefundHandlerTests()
    {
        _orders.FindAsync(_order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(_order);
        _payments.GetByOrderAsync(_order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(_ => _ledger.ToList());
        _payments.AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _ledger.Add(call.Arg<Payment>());
            return Task.CompletedTask;
        });
    }

    private Payment CompletedCharge(long kopecks)
    {
        var charge = Payment.Create(Tenant, _order.Id, Client, $"order-{Guid.NewGuid():N}", kopecks, "Хатха-йога",
            provider: PaymentProvider.Monobank);
        charge.MarkCompleted("callback", DateTimeOffset.UtcNow);
        _ledger.Add(charge);
        return charge;
    }

    private long Outstanding() => _order.OutstandingKopecks(_ledger.Select(SettlementLine.From));

    private RecordRefundHandler Handler() => new(_payments, _orders);

    private RecordRefundCommand Command(long kopecks) => new(Tenant, ConnectionOwner.Studio(Tenant), _order.Id, kopecks, "returned_by_host", "actor-1");

    // #9172 — the lock is committed by the context with whichever repository's save ends the unit of work (OrderProvisionRaceTests proves it on
    // Postgres), so the refund's own save is the commit; the separate order-repository save #9011 needed is gone.
    [Fact]
    public async Task TakesTheOrderLockBeforeReadingAnything_AndCommitsItsUnitOfWorkWithTheRefund()
    {
        CompletedCharge(50000);

        await Handler().HandleAsync(Command(20000), CancellationToken.None);

        Received.InOrder(() =>
        {
            _orders.LockOrderAsync(Tenant, _order.Id, Arg.Any<CancellationToken>());
            _orders.FindAsync(_order.Id, Tenant, Arg.Any<CancellationToken>());
            _payments.GetByOrderAsync(_order.Id, Tenant, Arg.Any<CancellationToken>());
            _payments.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task RefundingExactlyTheExcess_ClosesTheOverSettlement_WithoutAProviderCall()
    {
        var charge = CompletedCharge(50000);
        Assert.Equal(-20000, Outstanding());

        var refund = await Handler().HandleAsync(Command(20000), CancellationToken.None);

        Assert.Equal(0, Outstanding());
        Assert.Equal(SettlementKind.Refund, refund.Kind);
        Assert.Equal(PaymentStatus.Completed, refund.Status);
        Assert.Equal(20000, refund.AmountKopecks);
        Assert.Equal(charge.Id, refund.RefundOfPaymentId);
        Assert.Equal("actor-1", refund.RefundActorId);
        Assert.Equal(RefundSource.ManualReconciliation, refund.RefundSourceKind);
        await _payments.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheChargeItReverses_IsNotMutated()
    {
        var charge = CompletedCharge(50000);

        await Handler().HandleAsync(Command(20000), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, charge.Status);
    }

    [Fact]
    public async Task ARefundAboveTheExcess_IsRefused_AndRecordsNothing()
    {
        CompletedCharge(50000);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler().HandleAsync(Command(20001), CancellationToken.None));

        Assert.Equal("payment.refund_amount_invalid", ex.Message);
        Assert.Equal(-20000, Outstanding());
        await _payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task ANonPositiveAmount_IsRefused(long kopecks)
    {
        CompletedCharge(50000);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler().HandleAsync(Command(kopecks), CancellationToken.None));

        Assert.Equal("payment.refund_amount_invalid", ex.Message);
    }

    [Fact]
    public async Task ASecondIdenticalCall_IsRefused_SoTheMoneyIsNeverRecordedTwice()
    {
        CompletedCharge(50000);
        await Handler().HandleAsync(Command(20000), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler().HandleAsync(Command(20000), CancellationToken.None));

        Assert.Equal("payment.order_not_over_settled", ex.Message);
        Assert.Equal(0, Outstanding());
    }

    [Fact]
    public async Task AnOrderThatIsNotOverSettled_HasNothingToRefund()
    {
        CompletedCharge(30000);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler().HandleAsync(Command(100), CancellationToken.None));

        Assert.Equal("payment.order_not_over_settled", ex.Message);
    }

    [Fact]
    public async Task APartialRefund_LeavesTheRemainderOverSettled()
    {
        CompletedCharge(50000);

        await Handler().HandleAsync(Command(5000), CancellationToken.None);

        Assert.Equal(-15000, Outstanding());
    }

    [Fact]
    public async Task AnUnknownOrder_IsRefused()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler().HandleAsync(new RecordRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), OrderId.New(), 100, "r", "a"), CancellationToken.None));

        Assert.Equal("payment.order_not_found", ex.Message);
    }

    [Fact]
    public async Task TheRefundNamesACharge_ThatCanStillCoverIt()
    {
        var small = CompletedCharge(1000);
        var big = CompletedCharge(50000);
        _ = small;

        var refund = await Handler().HandleAsync(Command(20000), CancellationToken.None);

        Assert.Equal(big.Id, refund.RefundOfPaymentId);
    }
}
