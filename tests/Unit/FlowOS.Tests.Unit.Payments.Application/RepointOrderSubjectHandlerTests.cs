using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #3443 / #3447 / ADR-0017 — the write behind a reschedule. It moves which booking the order stands for,
// and (#3447) restates what is owed against the new subject's own price rather than keeping the old
// class's number: a move up reopens the Pay key through the ordinary AmountDueKopecks/OutstandingKopecks
// mechanism, and a move down marks what is held beyond the new price to go back on the charges that took it
// (D52-X69 item 4, #12298), rather than letting it disappear.
public sealed class RepointOrderSubjectHandlerTests
{
    private static readonly DateTimeOffset Paid = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());

    private static Order SeedOrder(SeedableOrderRepository orders, string subjectRef, long amountDueKopecks = 10_000)
    {
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, subjectRef, amountDueKopecks, "class", DateTimeOffset.UtcNow);
        orders.Seed(order);
        return order;
    }

    private static RepointOrderSubjectCommand Command(
        string from, string to, long newAmountDueKopecks, string newDescription = "class")
        => new(Tenant, from, to, newAmountDueKopecks, newDescription);

    [Fact]
    public async Task Repoint_MovesTheOrderToTheNewSubject_AndKeepsTheOldOneInTheTrail()
    {
        var orders = new SeedableOrderRepository();
        var order = SeedOrder(orders, "booking-a");

        await new RepointOrderSubjectHandler(orders, new SeedablePaymentRepository(), new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 10_000), CancellationToken.None);

        Assert.Equal(["booking-a", "booking-b"], order.SubjectRefs);
        Assert.Equal("booking-b", order.CurrentSubjectRef);
    }

    [Fact]
    public async Task Repoint_ToTheSamePrice_LeavesTheAmountDueUntouched()
    {
        var orders = new SeedableOrderRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 25_000);

        await new RepointOrderSubjectHandler(orders, new SeedablePaymentRepository(), new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 25_000), CancellationToken.None);

        Assert.Equal(25_000, order.AmountDueKopecks);
    }

    // A move to a MORE expensive class: the balance restates upward and nothing else is minted — the
    // ordinary OutstandingKopecks/CanOpenCheckout mechanism reopens the Pay key on its own.
    [Fact]
    public async Task Repoint_ToAMoreExpensiveClass_RestatesTheAmountDueUpward_AndCreatesNoSettlementRow()
    {
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 25_000);

        await new RepointOrderSubjectHandler(orders, payments, new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 40_000, "Аштанга-йога"), CancellationToken.None);

        Assert.Equal(40_000, order.AmountDueKopecks);
        Assert.Equal("Аштанга-йога", order.Description);
        Assert.Empty(await payments.GetByOrderAsync(order.Id, Tenant, CancellationToken.None));
    }

    // A move to a CHEAPER class after the order was already settled: the drop is money the studio is
    // holding that it now owes back, and it must be recorded — not silently kept.
    [Fact]
    public async Task Repoint_ToACheaperClass_AfterTheOrderWasSettled_OwesTheDifferenceBack()
    {
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 40_000);
        var charge = Payment.Create(Tenant, order.Id, Client, "booking-a", 40_000, "class");
        charge.MarkCompleted("{}", DateTimeOffset.UtcNow);
        payments.Seed(charge);

        await new RepointOrderSubjectHandler(orders, payments, new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 25_000), CancellationToken.None);

        Assert.Equal(25_000, order.AmountDueKopecks);

        var settlements = await payments.GetByOrderAsync(order.Id, Tenant, CancellationToken.None);
        Assert.Equal(PaymentStatus.RefundOwed, charge.Status);
        Assert.Equal(15_000, charge.RefundOwedKopecks);
        Assert.DoesNotContain(settlements, p => p.Kind == SettlementKind.CreditOwed);

        // Marking it owed moves no money: an already-settled order stays settled until the return is confirmed.
        Assert.True(order.IsSettled(settlements.Select(SettlementLine.From)));
    }

    // #10905 (audit M12) — only a fully settled order used to be looked at, so a PARTLY paid order moved to a class cheaper than what was already paid
    // was over-settled in silence. What goes back is the money held beyond the new price, whatever the order looked like before.
    [Theory]
    [InlineData(30_000, 25_000, 40_000, 5_000)]
    [InlineData(35_000, 20_000, 40_000, 15_000)]
    public async Task Repoint_ToAClassCheaperThanWhatWasAlreadyPaid_OnAPartlyPaidOrder_OwesTheOverpaymentBack(
        long paid, long newPrice, long oldPrice, long expectedBack)
    {
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: oldPrice);
        var charge = Payment.Create(Tenant, order.Id, Client, "booking-a", paid, "class");
        charge.MarkCompleted("{}", Paid);
        payments.Seed(charge);

        await new RepointOrderSubjectHandler(orders, payments, new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", newPrice), CancellationToken.None);

        Assert.Equal(expectedBack, charge.RefundOwedKopecks);
    }

    // The control for the above: a partly paid order moved to a class that still costs more than was paid owes the difference — nothing is held over.
    [Fact]
    public async Task Repoint_OnAPartlyPaidOrder_ToAClassStillDearerThanWhatWasPaid_OwesNothingBack()
    {
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 40_000);
        var charge = Payment.Create(Tenant, order.Id, Client, "booking-a", 20_000, "class");
        charge.MarkCompleted("{}", Paid);
        payments.Seed(charge);

        await new RepointOrderSubjectHandler(orders, payments, new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 30_000), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, charge.Status);
    }

    // The control: an UNSETTLED order moving to a cheaper class simply owes less. Nothing is owed BACK,
    // because nothing was ever received — a credit line here would invent an obligation from thin air.
    [Fact]
    public async Task Repoint_ToACheaperClass_WhenTheOrderWasNotSettled_RecordsNoCreditLine()
    {
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 40_000);

        await new RepointOrderSubjectHandler(orders, payments, new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 25_000), CancellationToken.None);

        Assert.Equal(25_000, order.AmountDueKopecks);
        Assert.Empty(await payments.GetByOrderAsync(order.Id, Tenant, CancellationToken.None));
    }

    [Fact]
    public async Task Repoint_NoOrderForThatSubject_CreatesNothing()
    {
        // The ordinary case for a booking that never reached checkout. An order states what is OWED, so
        // minting one here would invent a debt the studio never charged.
        var orders = new SeedableOrderRepository();

        await new RepointOrderSubjectHandler(orders, new SeedablePaymentRepository(), new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 10_000), CancellationToken.None);

        Assert.Null(await orders.FindBySubjectRefAsync(Tenant, "booking-b", CancellationToken.None));
    }

    [Fact]
    public async Task Repoint_AnotherTenantsOrder_IsNotReached()
    {
        var orders = new SeedableOrderRepository();
        var otherTenant = TenantId.New();
        var other = Order.Create(otherTenant, ConnectionOwner.Studio(otherTenant), Client, "booking-a", 10_000, "class", DateTimeOffset.UtcNow);
        orders.Seed(other);

        await new RepointOrderSubjectHandler(orders, new SeedablePaymentRepository(), new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 10_000), CancellationToken.None);

        Assert.Equal(["booking-a"], other.SubjectRefs);
    }

    [Fact]
    public async Task Repoint_RepeatedDelivery_DoesNotGrowTheTrail()
    {
        var orders = new SeedableOrderRepository();
        var order = SeedOrder(orders, "booking-a");
        var payments = new SeedablePaymentRepository();
        var handler = new RepointOrderSubjectHandler(orders, payments, new InMemoryDiscountCoupons());
        var command = Command("booking-a", "booking-b", 10_000);

        await handler.HandleAsync(command, CancellationToken.None);
        // The second call now resolves the order by its OLD subject too — the trail is append-only — so
        // this is the real at-least-once shape, not a contrived one.
        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(["booking-a", "booking-b"], order.SubjectRefs);
    }

    // At-least-once redelivery of a completed cheaper-class repoint must not mint a second credit line —
    // the second call's own RepointSubject is a no-op (same current subject), so DeltaKopecks is 0 and the
    // handler's guard never fires again.
    [Fact]
    public async Task Repoint_RepeatedDeliveryOfACheaperClassMove_DoesNotDoubleWhatIsOwed()
    {
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 40_000);
        var charge = Payment.Create(Tenant, order.Id, Client, "booking-a", 40_000, "class");
        charge.MarkCompleted("{}", DateTimeOffset.UtcNow);
        payments.Seed(charge);
        var handler = new RepointOrderSubjectHandler(orders, payments, new InMemoryDiscountCoupons());
        var command = Command("booking-a", "booking-b", 25_000);

        await handler.HandleAsync(command, CancellationToken.None);
        var again = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Empty(again);
        Assert.Equal(15_000, charge.RefundOwedKopecks);
    }
    // #9044 — a discounted trial (list 350, owes 150) moved to a class at the SAME list price still owes 150: the order moves by the difference of the list
    // prices, it is not restated to the new list price.
    [Fact]
    public async Task Repoint_OfADiscountedTrial_ToTheSameListPrice_KeepsTheDiscountedAmount()
    {
        var orders = new SeedableOrderRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 15_000);

        await new RepointOrderSubjectHandler(orders, new SeedablePaymentRepository(), new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 35_000) with { PriorSubjectListPriceKopecks = 35_000 }, CancellationToken.None);

        Assert.Equal(15_000, order.AmountDueKopecks);
    }

    [Fact]
    public async Task Repoint_OfADiscountedTrial_ToAPricierClass_AddsOnlyTheListPriceDifference()
    {
        var orders = new SeedableOrderRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 15_000);

        await new RepointOrderSubjectHandler(orders, new SeedablePaymentRepository(), new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 45_000) with { PriorSubjectListPriceKopecks = 35_000 }, CancellationToken.None);

        Assert.Equal(25_000, order.AmountDueKopecks);
    }

    [Fact]
    public async Task Repoint_OfADiscountedTrial_ToACheaperClass_NeverOwesLessThanNothing()
    {
        var orders = new SeedableOrderRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 15_000);

        await new RepointOrderSubjectHandler(orders, new SeedablePaymentRepository(), new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 10_000) with { PriorSubjectListPriceKopecks = 35_000 }, CancellationToken.None);

        Assert.Equal(0, order.AmountDueKopecks);
    }

    [Fact]
    public async Task Repoint_WithoutAPriorListPrice_StillRestatesToTheNewListPrice()
    {
        var orders = new SeedableOrderRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 15_000);

        await new RepointOrderSubjectHandler(orders, new SeedablePaymentRepository(), new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 35_000), CancellationToken.None);

        Assert.Equal(35_000, order.AmountDueKopecks);
    }

    // D52-X69a (#12188) — the difference of a cheaper class goes back the way it was paid, on the newest charge first.
    [Fact]
    public async Task Repoint_ReturningTheDifference_MarksTheNewestChargeOwedForTheDifferenceOnly_AndRecordsWhoPaid()
    {
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 40_000);
        var charge = Payment.Create(Tenant, order.Id, Client, "booking-a", 40_000, "class", provider: PaymentProvider.LiqPay);
        charge.MarkCompleted("{}", Paid);
        payments.Seed(charge);

        var owed = await new RepointOrderSubjectHandler(orders, payments, new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 25_000), CancellationToken.None);

        var row = Assert.Single(owed);
        Assert.Equal(15_000, row.OwedKopecks);
        Assert.True(row.PaidOnline);
        Assert.Equal(PaymentStatus.RefundOwed, charge.Status);
        Assert.Equal(15_000, charge.RefundOwedKopecks);
        Assert.Equal(RefundOwedReason.TransferDifference, charge.RefundReason);
        Assert.DoesNotContain(await payments.GetByOrderAsync(order.Id, Tenant, CancellationToken.None), p => p.Kind is SettlementKind.CreditOwed);
    }

    [Fact]
    public async Task Repoint_ReturningTheDifference_TakesTheNewestFirst_AndTheNextWhenItIsNotEnough()
    {
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 30_000);
        var older = Payment.Create(Tenant, order.Id, Client, "booking-a", 20_000, "class", provider: PaymentProvider.LiqPay);
        older.MarkCompleted("{}", new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero));
        var newer = Payment.Create(Tenant, order.Id, Client, "booking-a", 10_000, "class", provider: PaymentProvider.LiqPay);
        newer.MarkCompleted("{}", new DateTimeOffset(2026, 11, 2, 9, 0, 0, TimeSpan.Zero));
        payments.Seed(older);
        payments.Seed(newer);

        var owed = await new RepointOrderSubjectHandler(orders, payments, new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 5_000), CancellationToken.None);

        Assert.Equal([newer.Id, older.Id], owed.Select(o => o.PaymentId));
        Assert.Equal(10_000, owed[0].OwedKopecks);
        Assert.Equal(15_000, owed[1].OwedKopecks);
        Assert.Null(newer.RefundOwedKopecks);
        Assert.Equal(15_000, older.RefundOwedKopecks);
    }

    // A charge that already had part of it refunded can give only what is left; its owed figure counts what went back too, so the ledger does not call it done early.
    [Fact]
    public async Task Repoint_ReturningTheDifference_OnAChargePartlyRefundedBefore_CountsWhatWentBackInTheOwedFigure()
    {
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 40_000);
        var charge = Payment.Create(Tenant, order.Id, Client, "booking-a", 40_000, "class", provider: PaymentProvider.LiqPay);
        charge.MarkCompleted("{}", Paid);
        var earlier = Payment.CreateRefundAttempt(Tenant, order.Id, charge, 10_000, "refund-1", "booking.cancelled", Paid);
        earlier.MarkRefundConfirmed(Paid);
        payments.Seed(charge);
        payments.Seed(earlier);

        var owed = await new RepointOrderSubjectHandler(orders, payments, new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 10_000), CancellationToken.None);

        var row = Assert.Single(owed);
        Assert.Equal(20_000, row.OwedKopecks);
        Assert.Equal(30_000, charge.RefundOwedKopecks);
        Assert.Equal(20_000, charge.RefundDueKopecks - RefundLedger.AlreadyRefunded(charge, [charge, earlier]));
    }

    // #12311 — a second order that took no money is the same debt twice; one that holds money is a record and stays.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Repoint_WithASecondOrderOnTheNewSubject_VoidsItOnlyWhenItHoldsNoMoney(bool paid, bool voided)
    {
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        SeedOrder(orders, "booking-a");
        var second = SeedOrder(orders, "booking-b");
        if (paid)
        {
            var charge = Payment.Create(Tenant, second.Id, Client, "booking-b", 10_000, "class");
            charge.MarkCompleted("{}", Paid);
            payments.Seed(charge);
        }

        await new RepointOrderSubjectHandler(orders, payments, new InMemoryDiscountCoupons())
            .HandleAsync(Command("booking-a", "booking-b", 10_000), CancellationToken.None);

        Assert.Equal(voided, second.IsVoided);
    }

    // #12298 — a second cheaper move before the first difference went back: the same charge owes both, and nothing is counted twice or left as a credit.
    [Fact]
    public async Task Repoint_AgainWhileTheDifferenceIsStillOwed_RaisesWhatTheChargeOwes_AndMintsNoCredit()
    {
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 40_000);
        var charge = Payment.Create(Tenant, order.Id, Client, "booking-a", 40_000, "class", provider: PaymentProvider.LiqPay);
        charge.MarkCompleted("{}", Paid);
        payments.Seed(charge);
        var handler = new RepointOrderSubjectHandler(orders, payments, new InMemoryDiscountCoupons());
        await handler.HandleAsync(Command("booking-a", "booking-b", 30_000), CancellationToken.None);

        var owed = await handler.HandleAsync(Command("booking-b", "booking-c", 25_000), CancellationToken.None);

        Assert.Equal(5_000, Assert.Single(owed).OwedKopecks);
        Assert.Equal(15_000, charge.RefundDueKopecks);
        Assert.DoesNotContain(await payments.GetByOrderAsync(order.Id, Tenant, CancellationToken.None), p => p.Kind is SettlementKind.CreditOwed);
    }
}
