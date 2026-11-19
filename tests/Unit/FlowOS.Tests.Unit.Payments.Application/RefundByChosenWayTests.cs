// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

public sealed class RefundByChosenWayTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 9, 0, 0, TimeSpan.Zero);

    private sealed class Fixture
    {
        public IPaymentRepository Payments { get; } = Substitute.For<IPaymentRepository>();
        public IRefundProvider Provider { get; } = Substitute.For<IRefundProvider>();
        public Order Order { get; }
        public Payment Original { get; }
        public RefundByChosenWayHandler Handler { get; }

        public Fixture(RefundDestination? chosen, bool cashAccepted)
        {
            Order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, $"booking-{Guid.NewGuid():N}", 10000, "Хатха-йога", Now);
            Original = Payment.Create(Tenant, Order.Id, Client, $"order-{Guid.NewGuid():N}", 10000, "Хатха-йога", provider: PaymentProvider.LiqPay);
            Original.MarkCompleted("callback", Now);
            Original.MarkRefundOwed("booking.cancelled", Now);

            Payments.FindAsync(Original.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Original);
            Payments.GetByOrderAsync(Order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<Payment>>([Original]));
            Payments.TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);
            Payments.TrySaveConcurrentlyAsync(Arg.Any<IReadOnlyCollection<Payment>>(), Arg.Any<CancellationToken>()).Returns(true);

            var orders = Substitute.For<IOrderRepository>();
            orders.FindAsync(Order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Order);

            var policies = Substitute.For<ITenantPaymentPolicyRepository>();
            if (chosen is { } way)
            {
                var policy = TenantPaymentPolicy.Create(Tenant, PaymentTimingPolicy.Off, Now);
                policy.SetRefundDestination(way, Now);
                policy.SetCashAccepted(cashAccepted, Now);
                policies.FindByTenantAsync(Tenant, Arg.Any<CancellationToken>()).Returns(policy);
            }

            Provider.Provider.Returns(PaymentProvider.LiqPay);
            Provider.RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedSuccess)));
            var settle = new SettleRefundHandler(Payments, orders, new RefundProviderRegistry([Provider]));
            Handler = new RefundByChosenWayHandler(Payments, orders, policies, settle, TimeProvider.System);
        }

        public Task<RefundByChosenWayResult> RefundAsync(long? amount = null) => Handler.HandleAsync(
            new RefundByChosenWayCommand(Tenant, ConnectionOwner.Studio(Tenant), Original.Id, amount, "host_settled", "host-1"),
            CancellationToken.None);
    }

    [Fact]
    public async Task NoSetting_GoesTheSameWay_ThroughTheProvider()
    {
        var f = new Fixture(chosen: null, cashAccepted: true);

        var result = await f.RefundAsync();

        Assert.Equal(RefundDestination.SameWay, result.Way);
        Assert.Null(result.FallbackReason);
        Assert.Equal(SettlementKind.Refund, result.Refund.Kind);
        await f.Provider.Received(1).RefundAsync(Arg.Any<RefundReference>(), 10000, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CashChosenAndAccepted_IsRecordedWithoutAProviderCall()
    {
        var f = new Fixture(RefundDestination.Cash, cashAccepted: true);

        var result = await f.RefundAsync();

        Assert.Equal(RefundDestination.Cash, result.Way);
        Assert.Null(result.FallbackReason);
        Assert.Equal(PaymentStatus.Refunded, f.Original.Status);
        Assert.Equal(RefundSource.ManualReconciliation, f.Original.RefundSourceKind);
        Assert.Equal("host-1", f.Original.RefundActorId);
        await f.Provider.DidNotReceive().RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CashChosenButCashSwitchedOff_FallsBackToTheSameWayWithATypedReason()
    {
        var f = new Fixture(RefundDestination.Cash, cashAccepted: false);

        var result = await f.RefundAsync();

        Assert.Equal(RefundDestination.SameWay, result.Way);
        Assert.Equal(RefundWay.CashNotAccepted, result.FallbackReason);
        await f.Provider.Received(1).RefundAsync(Arg.Any<RefundReference>(), 10000, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CashChosenForAPartOfThePayment_FallsBackToTheSameWayWithATypedReason()
    {
        var f = new Fixture(RefundDestination.Cash, cashAccepted: true);

        var result = await f.RefundAsync(amount: 4000);

        Assert.Equal(RefundDestination.SameWay, result.Way);
        Assert.Equal(RefundWay.CashCoversWholePaymentOnly, result.FallbackReason);
        await f.Provider.Received(1).RefundAsync(Arg.Any<RefundReference>(), 4000, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CashRefund_StillRequiresARefundOwedPayment()
    {
        var f = new Fixture(RefundDestination.Cash, cashAccepted: true);
        var completed = Payment.Create(Tenant, f.Order.Id, Client, $"order-{Guid.NewGuid():N}", 10000, "Хатха-йога", provider: PaymentProvider.LiqPay);
        completed.MarkCompleted("callback", Now);
        f.Payments.FindAsync(completed.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(completed);
        f.Payments.GetByOrderAsync(f.Order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Payment>>([completed]));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => f.Handler.HandleAsync(
            new RefundByChosenWayCommand(Tenant, ConnectionOwner.Studio(Tenant), completed.Id, null, "host_settled", "host-1"),
            CancellationToken.None));

        Assert.Equal("payment.refund_requires_refund_owed", error.Message);
    }

    // #10905 (audit B, H2) — a provider refund whose outcome is Unknown stays Pending; recording the same money as handed back in cash would let the
    // reconciler later confirm the provider attempt too: the customer is paid back twice. SettleRefundHandler refuses on a Pending attempt; the cash path must too.
    [Fact]
    public async Task CashRefund_IsRefusedWhileAProviderRefundAttemptIsStillPending()
    {
        var f = new Fixture(RefundDestination.Cash, cashAccepted: true);
        var pending = Payment.CreateRefundAttempt(Tenant, f.Order.Id, f.Original, 10000, $"{f.Original.ProviderOrderRef}:refund:x", "host_settled", Now);
        f.Payments.GetByOrderAsync(f.Order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Payment>>([f.Original, pending]));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => f.RefundAsync());

        Assert.Equal("payment.refund_already_pending", error.Message);
        Assert.Equal(PaymentStatus.RefundOwed, f.Original.Status);
    }

    // #10905 (audit B) — a provider that rejects a refund with an EMPTY failure code used to make the handler throw (`ThrowIfNullOrWhiteSpace` in
    // MarkRefundRejected), after the provider call had already answered: `??` lets "" through. A blank code falls back to the generic one.
    [Fact]
    public async Task ARefundRejectedWithABlankFailureCode_IsRecordedAsRejected_NotAThrow()
    {
        var f = new Fixture(chosen: null, cashAccepted: true);
        f.Provider.RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedRejected, "")));

        var result = await f.RefundAsync();

        Assert.Equal(PaymentStatus.RefundFailed, result.Refund.Status);
        Assert.Equal("provider_rejected", result.Refund.FailureCode);
    }

    [Fact]
    public async Task CashRefund_IsRefusedForAnotherPayee()
    {
        var f = new Fixture(RefundDestination.Cash, cashAccepted: true);
        var stranger = ConnectionOwner.Practitioner(PlatformActorId.New());

        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Handler.HandleAsync(
            new RefundByChosenWayCommand(Tenant, stranger, f.Original.Id, null, "host_settled", "host-1"), CancellationToken.None));

        Assert.Equal(PaymentStatus.RefundOwed, f.Original.Status);
    }

    [Theory]
    [InlineData(RefundDestination.SameWay, true, true, RefundDestination.SameWay, null)]
    [InlineData(RefundDestination.SameWay, false, false, RefundDestination.SameWay, null)]
    [InlineData(RefundDestination.Cash, true, true, RefundDestination.Cash, null)]
    [InlineData(RefundDestination.Cash, false, true, RefundDestination.SameWay, RefundWay.CashNotAccepted)]
    [InlineData(RefundDestination.Cash, true, false, RefundDestination.SameWay, RefundWay.CashCoversWholePaymentOnly)]
    [InlineData(RefundDestination.Cash, false, false, RefundDestination.SameWay, RefundWay.CashNotAccepted)]
    public void Resolve_HonoursTheChosenWayOrFallsBackWithAReason(
        RefundDestination chosen, bool cashAccepted, bool whole, RefundDestination expected, string? reason)
    {
        var way = RefundWay.Resolve(chosen, cashAccepted, whole);

        Assert.Equal(expected, way.Way);
        Assert.Equal(reason, way.FallbackReason);
        Assert.Equal(reason is not null, way.IsFallback);
    }
}
