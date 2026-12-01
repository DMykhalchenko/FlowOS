using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Tests.Unit.Payments.Domain;

// ADR-0017 / #3442 — an order owns what is owed; a settlement is a row against it; paid-state is the
// balance of those rows and is stored nowhere. These tests are that arithmetic and that append-only list,
// which is all the aggregate is.
public sealed class OrderTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 7, 30, 12, 0, 0, TimeSpan.Zero);

    private static Order NewOrder(long amountDueKopecks = 30000, string subjectRef = "booking-1")
        => Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, subjectRef, amountDueKopecks, "Хатха-йога", Now);

    private static SettlementLine Line(SettlementKind kind, long kopecks, PaymentStatus status)
        => new(kind, kopecks, status);

    [Fact]
    public void OutstandingKopecks_CountsOnce_AChargeRefundedInFullByACompletedRefundRow()
    {
        var charge = PaymentId.New();
        var order = NewOrder();

        var outstanding = order.OutstandingKopecks(
        [
            new(SettlementKind.Charge, 30000, PaymentStatus.Refunded, charge),
            new(SettlementKind.Refund, 30000, PaymentStatus.Completed, PaymentId.New(), charge),
        ]);

        Assert.Equal(30000, outstanding);
    }

    [Fact]
    public void OutstandingKopecks_StaysAtAmountDue_WhenAPartialRefundIsFollowedByAManualRefunded()
    {
        var charge = PaymentId.New();
        var order = NewOrder();

        var outstanding = order.OutstandingKopecks(
        [
            new(SettlementKind.Charge, 30000, PaymentStatus.Refunded, charge),
            new(SettlementKind.Refund, 10000, PaymentStatus.Completed, PaymentId.New(), charge),
        ]);

        Assert.Equal(30000, outstanding);
    }

    [Fact]
    public void OutstandingKopecks_StillNetsARefundRow_WhoseChargeIsRefundOwed()
    {
        var charge = PaymentId.New();
        var order = NewOrder();

        var outstanding = order.OutstandingKopecks(
        [
            new(SettlementKind.Charge, 30000, PaymentStatus.RefundOwed, charge),
            new(SettlementKind.Refund, 30000, PaymentStatus.Completed, PaymentId.New(), charge),
        ]);

        Assert.Equal(30000, outstanding);
    }

    [Fact]
    public void EnsureChargeable_RefusesAChargeAbovePrice_AfterAFullRefund()
    {
        var charge = PaymentId.New();
        var order = NewOrder();
        SettlementLine[] lines =
        [
            new(SettlementKind.Charge, 30000, PaymentStatus.Refunded, charge),
            new(SettlementKind.Refund, 30000, PaymentStatus.Completed, PaymentId.New(), charge),
        ];

        var ex = Assert.Throws<InvalidOperationException>(() => order.EnsureChargeable(60000, lines));

        Assert.Equal("payment.amount_exceeds_outstanding", ex.Message);
    }

    [Fact]
    public void Create_RaisesOrderCreated_AndStandsForItsFirstSubject()
    {
        var order = NewOrder();

        Assert.Equal("booking-1", order.CurrentSubjectRef);
        Assert.Equal(["booking-1"], order.SubjectRefs);
        Assert.Single(order.DomainEvents.OfType<OrderCreated>());
    }

    // A free class is an order that owes nothing, and it must exist so a comp against it can be recorded.
    // Only a negative amount is meaningless.
    [Fact]
    public void Create_AllowsZeroAmountDue()
    {
        var order = NewOrder(amountDueKopecks: 0);

        Assert.Equal(0, order.AmountDueKopecks);
        Assert.True(order.IsSettled([]));
    }

    [Fact]
    public void Create_RefusesANegativeAmountDue()
    {
        var error = Assert.Throws<InvalidOperationException>(() => NewOrder(amountDueKopecks: -1));

        Assert.Equal("payment.amount_invalid", error.Message);
    }

    // #5739 — a wholly unsettled order (no settlement row yet) has nowhere else to carry the client's
    // name, so it must carry its own rather than reading as anonymous until someone attempts to pay it.
    [Fact]
    public void Create_CarriesTheClientDisplayName_WhenGiven()
    {
        var order = Order.Create(
            Tenant, ConnectionOwner.Studio(Tenant), Client, "booking-1", 30000, "Хатха-йога", Now,
            clientDisplayName: "Оксана Ткаченко");

        Assert.Equal("Оксана Ткаченко", order.ClientDisplayName);
    }

    [Fact]
    public void Create_LeavesClientDisplayNameNull_WhenNotGiven()
    {
        var order = NewOrder();

        Assert.Null(order.ClientDisplayName);
    }

    // #5797 — the retroactive half of #5739: an order provisioned before that fix shipped has no other
    // writer for this property.
    [Fact]
    public void BackfillClientDisplayName_FillsANullName()
    {
        var order = NewOrder();

        order.BackfillClientDisplayName("Оксана Ткаченко");

        Assert.Equal("Оксана Ткаченко", order.ClientDisplayName);
    }

    // A name stamped AT OBLIGATION TIME must not be replaced by one read later — that is the exact
    // property that makes it worth carrying on the order at all.
    [Fact]
    public void BackfillClientDisplayName_NeverOverwritesAnExistingName()
    {
        var order = Order.Create(
            Tenant, ConnectionOwner.Studio(Tenant), Client, "booking-1", 30000, "Хатха-йога", Now,
            clientDisplayName: "Оксана Ткаченко");

        order.BackfillClientDisplayName("Хтось Інший");

        Assert.Equal("Оксана Ткаченко", order.ClientDisplayName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BackfillClientDisplayName_IgnoresABlankName(string? blank)
    {
        var order = NewOrder();

        order.BackfillClientDisplayName(blank!);

        Assert.Null(order.ClientDisplayName);
    }

    [Fact]
    public void AnOrderWithNoSettlements_OwesItsFullAmount()
    {
        var order = NewOrder();

        Assert.Equal(30000, order.OutstandingKopecks([]));
        Assert.False(order.IsSettled([]));
    }

    // The four kinds that settle, each carrying the full amount. A comp and a write-off move no money and
    // still close the balance — that is the point of recording them as rows instead of as an absent one.
    [Theory]
    [InlineData(SettlementKind.Charge)]
    [InlineData(SettlementKind.Cash)]
    [InlineData(SettlementKind.Comp)]
    [InlineData(SettlementKind.WriteOff)]
    public void ASettledRowOfTheFullAmount_ClearsTheBalance(SettlementKind kind)
    {
        var order = NewOrder();

        Assert.True(order.IsSettled([Line(kind, 30000, PaymentStatus.Completed)]));
    }

    [Fact]
    public void ARefundRow_SubtractsFromWhatWasSettled()
    {
        var order = NewOrder();

        var afterRefund = order.OutstandingKopecks([
            Line(SettlementKind.Charge, 30000, PaymentStatus.Completed),
            Line(SettlementKind.Refund, 30000, PaymentStatus.Completed),
        ]);

        Assert.Equal(30000, afterRefund);
    }

    [Fact]
    public void PartSettlements_AddUp()
    {
        var order = NewOrder();

        var outstanding = order.OutstandingKopecks([
            Line(SettlementKind.Cash, 10000, PaymentStatus.Accepted),
            Line(SettlementKind.Charge, 15000, PaymentStatus.Completed),
        ]);

        Assert.Equal(5000, outstanding);
    }

    // An attempt in flight is not money. Expired is the same claim one step further on: the sweep only
    // PRESUMED an abandoned checkout (#3417), and a late callback can still settle that row — so neither
    // may count until it actually does.
    [Theory]
    [InlineData(PaymentStatus.Pending)]
    [InlineData(PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Expired)]
    public void AnUnsettledRow_SettlesNothing(PaymentStatus status)
    {
        var order = NewOrder();

        Assert.Equal(30000, order.OutstandingKopecks([Line(SettlementKind.Charge, 30000, status)]));
    }

    // A refunded row's money came back, so it nets to zero — without needing a second row to say so.
    [Fact]
    public void ARefundedRow_SettlesNothing()
    {
        var order = NewOrder();

        Assert.Equal(30000, order.OutstandingKopecks([Line(SettlementKind.Charge, 30000, PaymentStatus.Refunded)]));
    }

    // DEC-069 — an obligation to refund is not a reversal: the studio is still holding the money, so the
    // order stays settled until something actually gives it back.
    [Fact]
    public void ARefundOwedRow_StillCountsAsReceived()
    {
        var order = NewOrder();

        Assert.True(order.IsSettled([Line(SettlementKind.Charge, 30000, PaymentStatus.RefundOwed)]));
    }

    // Over-settled reads as settled, not as a debt owed back to the studio: a comp recorded on top of a
    // charge that then landed must not make the order look unpaid by 30000.
    [Fact]
    public void AnOverSettledOrder_IsSettled()
    {
        var order = NewOrder();

        Assert.True(order.IsSettled([
            Line(SettlementKind.Charge, 30000, PaymentStatus.Completed),
            Line(SettlementKind.Comp, 30000, PaymentStatus.Accepted),
        ]));
    }

    [Fact]
    public void RepointSubject_AppendsAndKeepsTheTrail()
    {
        var order = NewOrder();
        order.ClearDomainEvents();

        order.RepointSubject("booking-2", 30000, "Хатха-йога", Now);

        Assert.Equal(["booking-1", "booking-2"], order.SubjectRefs);
        Assert.Equal("booking-2", order.CurrentSubjectRef);

        var repointed = Assert.Single(order.DomainEvents.OfType<OrderSubjectRepointed>());
        Assert.Equal("booking-1", repointed.PreviousSubjectRef);
        Assert.Equal("booking-2", repointed.SubjectRef);
    }

    // At-least-once delivery of whatever triggers a repoint must not grow the list without bound — and
    // must not keep restating the amount/description on every redelivery either.
    [Fact]
    public void RepointSubject_IsIdempotentOnRepeat()
    {
        var order = NewOrder();
        order.RepointSubject("booking-2", 30000, "Хатха-йога", Now);
        order.ClearDomainEvents();

        order.RepointSubject("booking-2", 30000, "Хатха-йога", Now);

        Assert.Equal(["booking-1", "booking-2"], order.SubjectRefs);
        Assert.Empty(order.DomainEvents.OfType<OrderSubjectRepointed>());
    }

    // A booking the order once stood for is still resolvable — losing it is what forced the reschedule
    // carry-forward to invent a second settled row under a second order id (DEC-070 step 1).
    [Fact]
    public void APreviousSubject_StaysResolvable()
    {
        var order = NewOrder();
        order.RepointSubject("booking-2", 30000, "Хатха-йога", Now);

        Assert.Contains("booking-1", order.SubjectRefs);
    }

    // #3447 — a repoint onto a differently-priced subject restates the balance instead of leaving the
    // order reading as settled against a price that no longer applies.
    [Fact]
    public void RepointSubject_ToAMoreExpensiveClass_RestatesTheAmountDueUpward()
    {
        var order = NewOrder(amountDueKopecks: 25000);

        var result = order.RepointSubject("booking-2", 40000, "Аштанга-йога", Now);

        Assert.Equal(40000, order.AmountDueKopecks);
        Assert.Equal("Аштанга-йога", order.Description);
        Assert.Equal(25000, result.PreviousAmountDueKopecks);
        Assert.Equal(40000, result.AmountDueKopecks);
        Assert.Equal(15000, result.DeltaKopecks);

        var repointed = Assert.Single(order.DomainEvents.OfType<OrderSubjectRepointed>());
        Assert.Equal(25000, repointed.PreviousAmountDueKopecks);
        Assert.Equal(40000, repointed.AmountDueKopecks);
        Assert.Equal("Хатха-йога", repointed.PreviousDescription);
        Assert.Equal("Аштанга-йога", repointed.Description);
    }

    [Fact]
    public void RepointSubject_ToACheaperClass_RestatesTheAmountDueDownward()
    {
        var order = NewOrder(amountDueKopecks: 40000);

        var result = order.RepointSubject("booking-2", 25000, "Хатха-йога", Now);

        Assert.Equal(25000, order.AmountDueKopecks);
        Assert.Equal(-15000, result.DeltaKopecks);
    }

    // A pure re-delivery must be a full no-op — including no amount/description churn — even if the
    // caller happened to pass a different price for the same current subject.
    [Fact]
    public void RepointSubject_RepeatedDelivery_NeverRestatesTheAmount()
    {
        var order = NewOrder(amountDueKopecks: 30000);
        order.RepointSubject("booking-2", 30000, "Хатха-йога", Now);
        order.ClearDomainEvents();

        var result = order.RepointSubject("booking-2", 99000, "Some other class", Now);

        Assert.Equal(30000, order.AmountDueKopecks);
        Assert.Equal("Хатха-йога", order.Description);
        Assert.Equal(0, result.DeltaKopecks);
        Assert.Empty(order.DomainEvents.OfType<OrderSubjectRepointed>());
    }

    [Fact]
    public void RepointSubject_NegativeAmount_Throws()
    {
        var order = NewOrder();

        var error = Assert.Throws<InvalidOperationException>(() => order.RepointSubject("booking-2", -1, "Хатха-йога", Now));
        Assert.Equal("payment.amount_invalid", error.Message);
    }

    // #3684 — cancelling a booking that never had money collected against it removes the obligation
    // entirely: the order reads settled and owes nothing, regardless of its stated AmountDueKopecks.
    [Fact]
    public void Void_ClearsTheDebt_WhenNothingWasCollected()
    {
        var order = NewOrder();

        order.Void([], "booking.cancelled", Now);

        Assert.True(order.IsVoided);
        Assert.Equal(0, order.OutstandingKopecks([]));
        Assert.True(order.IsSettled([]));
        Assert.Equal("booking.cancelled", order.VoidReason);
        Assert.Equal(Now, order.VoidedAt);
    }

    [Fact]
    public void Void_RaisesOrderVoided()
    {
        var order = NewOrder();
        order.ClearDomainEvents();

        order.Void([], "booking.cancelled", Now);

        var voided = Assert.Single(order.DomainEvents.OfType<OrderVoided>());
        Assert.Equal(order.Id, voided.OrderId);
        Assert.Equal("booking.cancelled", voided.Reason);
    }

    // At-least-once delivery of whatever triggers a void must not raise a second event or overwrite the
    // first reason.
    [Fact]
    public void Void_IsIdempotentOnRepeat()
    {
        var order = NewOrder();
        order.Void([], "booking.cancelled", Now);
        order.ClearDomainEvents();

        order.Void([], "some.other.reason", Now);

        Assert.Equal("booking.cancelled", order.VoidReason);
        Assert.Empty(order.DomainEvents.OfType<OrderVoided>());
    }

    // The debt was real and paid; that money is owed BACK on the Payment side, not voided away here — a
    // paid order must not silently stop reading as settled-and-paid.
    [Theory]
    [InlineData(PaymentStatus.Completed)]
    [InlineData(PaymentStatus.Accepted)]
    public void Void_RefusesAnOrderWithSettledMoney(PaymentStatus status)
    {
        var order = NewOrder();

        var error = Assert.Throws<InvalidOperationException>(
            () => order.Void([Line(SettlementKind.Charge, 30000, status)], "booking.cancelled", Now));

        Assert.Equal("payment.order_has_settlements", error.Message);
        Assert.False(order.IsVoided);
    }

    // The ledger's own line, read off a real Payment rather than hand-built — so a change to how a
    // settlement row reports itself cannot pass this suite while breaking the balance.
    // D52-X39b (#11551) — the person behind a manual confirmation travels on the event, and is optional.
    [Fact]
    public void Accept_NamesWhoConfirmed_OnlyWhenSomeoneIsGiven()
    {
        var order = NewOrder();
        var person = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();
        var named = Payment.Create(Tenant, order.Id, Client, "booking-1", 30000, "Хатха-йога", SettlementKind.Cash);
        var unnamed = Payment.Create(Tenant, order.Id, Client, "booking-2", 30000, "Хатха-йога", SettlementKind.Cash);

        named.Accept("cash", Now, person);
        unnamed.Accept("cash", Now);

        Assert.Equal(person, Assert.Single(named.DomainEvents.OfType<FlowOS.Modules.Payments.Domain.Events.PaymentAccepted>()).ConfirmedBy);
        Assert.Null(Assert.Single(unnamed.DomainEvents.OfType<FlowOS.Modules.Payments.Domain.Events.PaymentAccepted>()).ConfirmedBy);
    }

    [Fact]
    public void SettlementLine_ReadsARealPaymentsKindAmountAndStatus()
    {
        var order = NewOrder();
        var payment = Payment.Create(Tenant, order.Id, Client, "booking-1", 30000, "Хатха-йога", SettlementKind.Cash);
        payment.Accept("cash", Now);

        var line = SettlementLine.From(payment);

        Assert.Equal(SettlementKind.Cash, line.Kind);
        Assert.Equal(30000, line.AmountKopecks);
        Assert.Equal(PaymentStatus.Accepted, line.Status);
        Assert.True(order.IsSettled([line]));
    }

    // #3988 — the order's window ran out with no settlement row EVER created against it. It ANNOUNCES and
    // does not void, and that asymmetry against Void is the whole design: what an unattempted order means
    // depends on what it is for, and Payments is the one module that must not know. A membership purchase
    // without money is nothing and must be cancelled; a booking's is a held seat still settleable at the
    // desk. Voiding here would destroy the second to fix the first.
    [Fact]
    public void LapseWithoutAttempt_AnnouncesAndDoesNotVoid()
    {
        var order = NewOrder();

        order.LapseWithoutAttempt(Now);

        Assert.Equal(Now, order.AttemptLapsedAt);
        Assert.False(order.IsVoided);
        Assert.Equal(30000, order.OutstandingKopecks([]));

        var announced = Assert.Single(order.DomainEvents.OfType<OrderAbandonedWithoutAttempt>());
        Assert.Equal(order.Id, announced.OrderId);
        Assert.Equal(order.CurrentSubjectRef, announced.SubjectRef);
    }

    // The marker is what makes the 15-minute sweep survivable: without it, an order no subscriber acts on
    // re-announces on every tick for the life of the row. Mirrors Payment.FailureLapsedAt.
    [Fact]
    public void LapseWithoutAttempt_IsIdempotentOnRepeat()
    {
        var order = NewOrder();
        order.LapseWithoutAttempt(Now);
        order.ClearDomainEvents();

        order.LapseWithoutAttempt(Now.AddHours(1));

        Assert.Equal(Now, order.AttemptLapsedAt);
        Assert.Empty(order.DomainEvents.OfType<OrderAbandonedWithoutAttempt>());
    }

    // An order already taken off the books has nothing left to abandon, and announcing it would ask every
    // subscriber to act a second time on an obligation that is already gone.
    [Fact]
    public void LapseWithoutAttempt_SaysNothingAboutAnAlreadyVoidedOrder()
    {
        var order = NewOrder();
        order.Void([], "booking.cancelled", Now);
        order.ClearDomainEvents();

        order.LapseWithoutAttempt(Now.AddHours(1));

        Assert.Null(order.AttemptLapsedAt);
        Assert.Empty(order.DomainEvents.OfType<OrderAbandonedWithoutAttempt>());
    }

    // The announcement names what the order stands for NOW. The subject list is append-only (#3443), so a
    // repointed order must not announce the subject it no longer covers — that would cancel a purchase the
    // money has legitimately moved away from.
    [Fact]
    public void LapseWithoutAttempt_NamesTheCurrentSubject_NotTheOriginalOne()
    {
        var order = NewOrder();
        order.RepointSubject("booking-2", 30000, "Інше заняття", Now);

        order.LapseWithoutAttempt(Now);

        var announced = Assert.Single(order.DomainEvents.OfType<OrderAbandonedWithoutAttempt>());
        Assert.Equal("booking-2", announced.SubjectRef);
    }

    // #4544 / DEC-094 rule 1 — an order names who is OWED it, and the two ways that can be wrong are
    // "nobody" and "a studio that is not this one". Both are refused at construction, so neither state is
    // reachable rather than merely unlikely.
    [Fact]
    public void Create_WithNoPayee_IsRefused()
    {
        var tenant = TenantId.New();

        var refusal = Assert.Throws<InvalidOperationException>(() =>
            Order.Create(tenant, default, PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-1", 10_000, "Class", DateTimeOffset.UtcNow));

        Assert.Equal("payment.order_payee_missing", refusal.Message);
    }

    [Fact]
    public void Create_PaidToAStudioThatIsNotThisOrdersTenant_IsRefused()
    {
        var tenant = TenantId.New();

        var refusal = Assert.Throws<InvalidOperationException>(() =>
            Order.Create(tenant, ConnectionOwner.Studio(TenantId.New()), PaymentClientId.ForCrmClient(Guid.NewGuid()),
                "booking-1", 10_000, "Class", DateTimeOffset.UtcNow));

        Assert.Equal("payment.order_payee_foreign_studio", refusal.Message);
    }

    // The hoteling case, and the one the whole change exists for: a practitioner is paid for a class held
    // in a studio they do not own. Unconstrained by design — a platform actor has no tenant (DEC-011 (only its InstructorAssignment part is DEC-031's)).
    [Fact]
    public void Create_PaidToAPractitionerTeachingInSomeoneElsesStudio_IsAllowed()
    {
        var tenant = TenantId.New();
        var teacher = ConnectionOwner.Practitioner(PlatformActorId.New());

        var order = Order.Create(tenant, teacher, PaymentClientId.ForCrmClient(Guid.NewGuid()),
            "booking-1", 10_000, "Class", DateTimeOffset.UtcNow);

        Assert.Equal(teacher, order.Payee);
        Assert.Equal(tenant, order.TenantId);
    }

    // D52-X17a (#11261, layer 2) — the order a CANCELLED booking voided is reopened with the credit of its late payment; any other void stays.
    [Fact]
    public void ReinstateAfterLateSettlement_ReopensAnOrderACancelledBookingVoided()
    {
        var order = NewOrder();
        order.Void([], "booking.cancelled", Now);

        order.ReinstateAfterLateSettlement();

        Assert.False(order.IsVoided);
        Assert.Null(order.VoidReason);
    }

    [Fact]
    public void ReinstateAfterLateSettlement_RefusesAVoidThatWasSomeoneElsesWord()
    {
        var order = NewOrder();
        order.Void([], "host_cancelled_debt", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => order.ReinstateAfterLateSettlement());

        Assert.Equal("payment.order_void_not_reopenable", ex.Message);
        Assert.True(order.IsVoided);
    }

    [Fact]
    public void ReinstateAfterLateSettlement_OnAnOrderThatIsNotVoided_IsSilent()
    {
        var order = NewOrder();

        order.ReinstateAfterLateSettlement();

        Assert.False(order.IsVoided);
    }

    [Fact]
    public void ReinstateAfterLateSettlement_ReopensAnOrderAFailedMembershipPurchaseVoided()
    {
        var order = NewOrder();
        order.Void([], "membership_purchase.payment_failed", Now);

        order.ReinstateAfterLateSettlement();

        Assert.False(order.IsVoided);
    }
}
