// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// D52-X39 / D52-X39d (#11551, owner 2026-11-27) — the way back of a gift nobody activated: its expiry records the money owed to the buyer; the money actually returned makes the gift Refunded. Each «it
// happens» has a control beside it that changes one thing.
public sealed class MembershipGiftReturnHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset AfterDate = Now.AddMonths(6).AddDays(2);

    private readonly TenantId _tenant = TenantId.New();
    private readonly IMembershipGiftRepository _gifts = Substitute.For<IMembershipGiftRepository>();
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly List<Payment> _rows = [];
    private readonly MembershipGift _gift;
    private readonly Order _order;
    private readonly string _subject;

    public MembershipGiftReturnHandlersTests()
    {
        var plan = MembershipPlan.Create(_tenant, "8 занять", 8, false, 30, 160_000, giftValidMonths: 6);
        var purchase = MembershipPurchase.RequestGift(plan, MembershipClientId.New(), PlatformActorId.New(), "Марія", null, Now);
        _gift = purchase.IssueGift(GiftCode.New(), Now, TimeZoneInfo.Utc, Now);
        _subject = MembershipPurchaseOrderId.For(purchase.Id.Value);
        _order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), _subject, 160_000, plan.Name, Now);

        _gifts.FindAsync(_tenant, _gift.Id, Arg.Any<CancellationToken>()).Returns(_gift);
        _gifts.FindByPurchaseAsync(_tenant, purchase.Id.Value, Arg.Any<CancellationToken>()).Returns(_gift);
        _gifts.TrySaveConcurrentlyAsync(_gift, Arg.Any<CancellationToken>()).Returns(true);
        _orders.FindBySubjectRefAsync(_tenant, _subject, Arg.Any<CancellationToken>()).Returns(_order);
        _payments.GetByOrderAsync(_order.Id, _tenant, Arg.Any<CancellationToken>()).Returns(_ => _rows);
        _payments.TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);
        _payments.FindAsync(Arg.Any<PaymentId>(), _tenant, Arg.Any<CancellationToken>()).Returns(call => _rows.FirstOrDefault(p => p.Id == call.ArgAt<PaymentId>(0)));
    }

    private Payment Paid(SettlementKind kind = SettlementKind.Cash, long amount = 160_000)
    {
        var payment = Payment.Create(_tenant, _order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()), _subject + (_rows.Count == 0 ? "" : ":retry:" + Guid.NewGuid().ToString("N")), amount, "gift", kind);
        payment.Accept(kind == SettlementKind.Comp ? "comp" : "cash", Now);
        _rows.Add(payment);
        return payment;
    }

    private Task ExpireAsync()
    {
        _gift.Expire(AfterDate);
        var expired = _gift.DomainEvents.OfType<MembershipGiftExpired>().Single();
        var message = OutboxMessage.For(_tenant, typeof(MembershipGiftExpired).FullName!, JsonSerializer.Serialize(expired), AfterDate);
        return new PaymentRefundOwedOnMembershipGiftExpiredHandler(_gifts, _orders, _payments, NullLogger<PaymentRefundOwedOnMembershipGiftExpiredHandler>.Instance).HandleAsync(message, CancellationToken.None);
    }

    // The row goes back through the aggregate, and the event it raised is what the handler reads.
    private Task ReturnAsync(Payment payment, bool manually = false)
    {
        if (manually)
            payment.MarkRefundedManually("host_settled", Guid.NewGuid().ToString(), "bank-ref-1", AfterDate);
        else
            payment.MarkRefunded("host_settled", AfterDate);

        object raised = manually ? payment.DomainEvents.OfType<PaymentRefundedManually>().Single() : payment.DomainEvents.OfType<PaymentRefunded>().Single();
        var message = OutboxMessage.For(_tenant, raised.GetType().FullName!, JsonSerializer.Serialize(raised, raised.GetType()), AfterDate);
        MembershipGiftOnPaymentReturnedHandler handler = manually
            ? new MembershipGiftOnPaymentRefundedManuallyHandler(_gifts, _payments, NullLogger<MembershipGiftOnPaymentRefundedManuallyHandler>.Instance)
            : new MembershipGiftOnPaymentRefundedHandler(_gifts, _payments, NullLogger<MembershipGiftOnPaymentRefundedHandler>.Instance);
        Assert.Equal(message.EventType, handler.EventType);
        return handler.HandleAsync(message, CancellationToken.None);
    }

    [Fact]
    public async Task AnExpiredGift_LeavesItsMoneyOwedToTheBuyer_AndStaysExpired()
    {
        var payment = Paid();

        await ExpireAsync();

        Assert.Equal((PaymentStatus.RefundOwed, RefundOwedReason.GiftNotActivated, AfterDate), (payment.Status, payment.RefundReason, payment.RefundOwedAt));
        Assert.Equal(GiftState.Expired, _gift.State);
    }

    // #11684 — a charge already returned in full has nothing left to owe the buyer.
    [Fact]
    public async Task AChargeAlreadyReturnedInFull_IsNotMarkedOwed()
    {
        var payment = Paid();
        _rows.Add(Payment.CreateRecordedRefund(_tenant, _order.Id, payment, payment.AmountKopecks, payment.ProviderOrderRef + ":refund:earlier", "host_recorded", "host-1", Now));

        await ExpireAsync();

        Assert.Equal(PaymentStatus.Accepted, payment.Status);
    }

    [Fact]
    public async Task AGiftThatTookNoMoney_OwesNothing()
    {
        var payment = Paid(SettlementKind.Comp, 0);

        await ExpireAsync();

        Assert.Equal(PaymentStatus.Accepted, payment.Status);
    }

    [Fact]
    public async Task AGiftAlreadyReturned_ByTheTimeTheExpiryIsRead_OwesNothing()
    {
        var payment = Paid();
        _gift.Expire(AfterDate);
        var message = OutboxMessage.For(_tenant, typeof(MembershipGiftExpired).FullName!, JsonSerializer.Serialize(_gift.DomainEvents.OfType<MembershipGiftExpired>().Single()), AfterDate);
        _gift.Refund(AfterDate);

        await new PaymentRefundOwedOnMembershipGiftExpiredHandler(_gifts, _orders, _payments, NullLogger<PaymentRefundOwedOnMembershipGiftExpiredHandler>.Instance)
            .HandleAsync(message, CancellationToken.None);

        Assert.Equal(PaymentStatus.Accepted, payment.Status);
    }

    [Fact]
    public async Task AnOrderNowStandingForAnotherSubject_IsNotFlagged()
    {
        var payment = Paid();
        _order.RepointSubject("membership-purchase-" + Guid.NewGuid(), 160_000, "Another plan", Now);

        await ExpireAsync();

        Assert.Equal(PaymentStatus.Accepted, payment.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheMoneyBack_MakesAnExpiredGiftRefunded(bool manually)
    {
        var payment = Paid();
        await ExpireAsync();

        await ReturnAsync(payment, manually);

        Assert.Equal((GiftState.Refunded, AfterDate), (_gift.State, _gift.RefundedAt));
        await _gifts.Received(1).TrySaveConcurrentlyAsync(_gift, Arg.Any<CancellationToken>());
    }

    // A return before the date (a reversal at the provider): the gift can no longer be activated.
    [Fact]
    public async Task TheMoneyBackBeforeTheDate_ClosesTheGiftToActivation()
    {
        var payment = Paid();

        await ReturnAsync(payment);

        Assert.Equal(GiftState.Refunded, _gift.State);
        Assert.Equal("gift.refunded", Assert.Throws<InvalidOperationException>(() => _gift.Activate(PlatformActorId.New(), MembershipId.New(), Now)).Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASecondPaymentHandedBack_OrAPartStillOwed_LeavesTheGift(bool theOtherIsOwed)
    {
        var standing = Paid();
        var second = Paid();
        if (theOtherIsOwed)
            standing.MarkRefundOwed(RefundOwedReason.GiftNotActivated, Now);

        await ReturnAsync(second);

        Assert.Equal(GiftState.Issued, _gift.State);
        await _gifts.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<MembershipGift>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheMoneyBackAfterActivation_TakesNothingBack()
    {
        var payment = Paid();
        _gift.Activate(PlatformActorId.New(), MembershipId.New(), Now.AddDays(1));

        await ReturnAsync(payment);

        Assert.Equal(GiftState.Activated, _gift.State);
        await _gifts.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<MembershipGift>(), Arg.Any<CancellationToken>());
    }

    // Lost to an activation or the sweep: the message must come again.
    [Fact]
    public async Task ALostRace_IsDeliveredAgain()
    {
        var payment = Paid();
        _gifts.TrySaveConcurrentlyAsync(_gift, Arg.Any<CancellationToken>()).Returns(false);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => ReturnAsync(payment));

        Assert.Equal("payment.concurrent_modification", refused.Message);
    }

    [Fact]
    public async Task AReturnThatIsNotAMembershipPurchase_ReadsNothing()
    {
        var message = OutboxMessage.For(
            _tenant, typeof(PaymentRefunded).FullName!,
            JsonSerializer.Serialize(new PaymentRefunded(_tenant, PaymentId.New(), "booking-" + Guid.NewGuid(), "host_settled", AfterDate)), AfterDate);

        await new MembershipGiftOnPaymentRefundedHandler(_gifts, _payments, NullLogger<MembershipGiftOnPaymentRefundedHandler>.Instance).HandleAsync(message, CancellationToken.None);

        await _gifts.DidNotReceive().FindByPurchaseAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }
}
