using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #3820 — the money landing through a way that is NOT LiqPay. #3737 covered PaymentCompleted and only that;
// these are the three settlement events that reached nobody, leaving a paid-for purchase Requested forever.
//
// Each payload is produced by SERIALIZING THE REAL event, never by hand-writing the JSON the handler wants:
// two of these events carry fields PaymentCompleted does not (a method, a Monobank invoice id), and the
// handler reads all four through one payload type. A hand-written fixture would prove that decoder reads
// its own shape, which is not the question — the question is whether it reads what the outbox actually
// stores.
public sealed class MembershipGrantOnSettlementHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _clientId = Guid.NewGuid();

    // A studio on Monobank rather than LiqPay. Its invoice settles, and its client is entitled to exactly
    // the same membership — the provider is the studio's billing arrangement, not a property of the client's
    // purchase.
    [Fact]
    public async Task AMonobankSettlement_GrantsTheMembership()
    {
        var purchase = Purchase();
        var memberships = MembershipRepository();
        var handler = MonobankHandler(purchase, memberships);

        await handler.HandleAsync(MonobankMessage(purchase), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
        Assert.Equal(Created(memberships).Id, purchase.MembershipId);
    }

    // Cash at the desk (RecordOfflinePaymentCommand). The most ordinary purchase a small studio makes, and
    // the one that produced this bug report: the client hands over money, the staff member records it, and
    // before this handler nothing happened at all.
    [Fact]
    public async Task RecordedCash_GrantsTheMembership()
    {
        var purchase = Purchase();
        var memberships = MembershipRepository();

        await AcceptedHandler(purchase, memberships)
            .HandleAsync(AcceptedMessage(purchase, method: "cash"), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
        Assert.Equal(Created(memberships).Id, purchase.MembershipId);
    }

    // #6770 — the term travels plan → purchase → membership; a membership holds no reference back to its plan.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheGrantedMembership_CarriesTheIndividualCoverageThePurchaseSnapshotted(bool covers)
    {
        var purchase = Purchase(planName: "10 занять", visits: 10, isUnlimited: false, coversIndividualSessions: covers);
        var memberships = MembershipRepository();

        await AcceptedHandler(purchase, memberships)
            .HandleAsync(AcceptedMessage(purchase, method: "cash"), CancellationToken.None);

        Assert.Equal(covers, Created(memberships).CoversIndividualSessions);
    }

    // A comp settles through the same Payment.Accept, and it GRANTS — deliberately, not incidentally. The
    // staff member decided this client is entitled; that nothing changed hands is the refund half's
    // business (a comp is owed back to nobody), not the grant half's. Pinned as a test because the opposite
    // reading is entirely plausible and would silently strand every comped membership.
    [Fact]
    public async Task AComp_GrantsTheMembership_EvenThoughNoMoneyChangedHands()
    {
        var purchase = Purchase(planName: "10 занять", visits: 10, isUnlimited: false);
        var memberships = MembershipRepository();

        await AcceptedHandler(purchase, memberships)
            .HandleAsync(AcceptedMessage(purchase, method: "comp"), CancellationToken.None);

        var created = Created(memberships);
        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
        Assert.Equal("10 занять", created.PlanName);
        Assert.Equal(10, created.RemainingVisits);
    }

    // The in-person POS charge, confirmed by the bank (#2872).
    [Fact]
    public async Task AConfirmedPosCharge_GrantsTheMembership()
    {
        var purchase = Purchase();
        var memberships = MembershipRepository();

        await PosHandler(purchase, memberships)
            .HandleAsync(PosMessage(purchase), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
        Assert.Equal(Created(memberships).Id, purchase.MembershipId);
    }

    // The case redelivery alone never produces, and the reason four handlers can share one purchase safely.
    // A single Payment raises exactly one of these four (every transition demands IsSettleable and leaves a
    // terminal status), but a SECOND payment row against the same order can settle differently — a client
    // paying cash at the desk for a checkout that then settles online. Whichever drains first grants; the
    // other must find the purchase Completed and stop.
    //
    // Asserted as a COUNT of AddAsync calls: "the purchase is still Completed" would pass even if a second
    // membership had been built and then rejected by the aggregate, which is the failure this guards.
    [Fact]
    public async Task TwoDifferentSettlementsOnOnePurchase_GrantOnlyOneMembership()
    {
        var purchase = Purchase();
        var memberships = MembershipRepository();
        var purchases = PurchaseRepository(purchase);

        await AcceptedHandler(purchase, memberships, purchases)
            .HandleAsync(AcceptedMessage(purchase, method: "cash"), CancellationToken.None);
        var firstMembershipId = purchase.MembershipId;

        await MonobankHandler(purchase, memberships, purchases)
            .HandleAsync(MonobankMessage(purchase), CancellationToken.None);

        await memberships.Received(1).AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
        Assert.Equal(firstMembershipId, purchase.MembershipId);
    }

    // Every consumer sees every payment. A booking settling through Monobank must be read as "not mine" —
    // a permissive parser here would grant a membership to someone who bought a class, and it would do so
    // through the path with the least scrutiny.
    [Fact]
    public async Task ABookingsMonobankPayment_IsNotMine_AndIsIgnored()
    {
        var purchase = Purchase();
        var memberships = MembershipRepository();

        var message = Message(
            "FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted",
            new MonobankPaymentCompleted(
                _tenant, PaymentId.New(), BookingPaymentOrderId.For(Guid.NewGuid()),
                new MonobankInvoiceId("mono-inv-1"), DateTimeOffset.UtcNow));

        await MonobankHandler(purchase, memberships).HandleAsync(message, CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
        await memberships.DidNotReceive().AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
    }

    // Each subclass answers for exactly the event the outbox will hand it. Cheap to assert and it is what
    // the registration in Program.cs matches on — a typo here subscribes the handler to nothing at all,
    // which at runtime is indistinguishable from the bug this issue fixed.
    [Fact]
    public void EachHandler_DeclaresTheEventTypeItIsFor()
    {
        var purchase = Purchase();
        var memberships = MembershipRepository();

        Assert.Equal(
            "FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted",
            MonobankHandler(purchase, memberships).EventType);
        Assert.Equal(
            "FlowOS.Modules.Payments.Domain.Events.PaymentAccepted",
            AcceptedHandler(purchase, memberships).EventType);
        Assert.Equal(
            "FlowOS.Modules.Payments.Domain.Events.PosChargeCompleted",
            PosHandler(purchase, memberships).EventType);
    }

    private MembershipOnMonobankPaymentCompletedHandler MonobankHandler(
        MembershipPurchase purchase,
        IMembershipRepository memberships,
        IMembershipPurchaseRepository? purchases = null) =>
        new(purchases ?? PurchaseRepository(purchase), memberships, Substitute.For<IMembershipGiftRepository>(), StudioTime(),
            NullLogger<MembershipOnMonobankPaymentCompletedHandler>.Instance);

    private MembershipOnPaymentAcceptedHandler AcceptedHandler(
        MembershipPurchase purchase,
        IMembershipRepository memberships,
        IMembershipPurchaseRepository? purchases = null) =>
        new(purchases ?? PurchaseRepository(purchase), memberships, Substitute.For<IMembershipGiftRepository>(), StudioTime(),
            NullLogger<MembershipOnPaymentAcceptedHandler>.Instance);

    private MembershipOnPosChargeCompletedHandler PosHandler(
        MembershipPurchase purchase,
        IMembershipRepository memberships,
        IMembershipPurchaseRepository? purchases = null) =>
        new(purchases ?? PurchaseRepository(purchase), memberships, Substitute.For<IMembershipGiftRepository>(), StudioTime(),
            NullLogger<MembershipOnPosChargeCompletedHandler>.Instance);

    private OutboxMessage MonobankMessage(MembershipPurchase purchase) =>
        Message(
            "FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted",
            new MonobankPaymentCompleted(
                _tenant, PaymentId.New(), MembershipPurchaseOrderId.For(purchase.Id.Value),
                new MonobankInvoiceId("mono-inv-1"), DateTimeOffset.UtcNow));

    private OutboxMessage AcceptedMessage(MembershipPurchase purchase, string method) =>
        Message(
            "FlowOS.Modules.Payments.Domain.Events.PaymentAccepted",
            new PaymentAccepted(
                _tenant, PaymentId.New(), MembershipPurchaseOrderId.For(purchase.Id.Value),
                method, DateTimeOffset.UtcNow, Provider: null));

    private OutboxMessage PosMessage(MembershipPurchase purchase) =>
        Message(
            "FlowOS.Modules.Payments.Domain.Events.PosChargeCompleted",
            new PosChargeCompleted(
                _tenant, PaymentId.New(), MembershipPurchaseOrderId.For(purchase.Id.Value),
                DateTimeOffset.UtcNow));

    private OutboxMessage Message<TEvent>(string eventType, TEvent domainEvent) =>
        OutboxMessage.For(_tenant, eventType, JsonSerializer.Serialize(domainEvent), DateTimeOffset.UtcNow);

    private MembershipPurchase Purchase(
        string planName = "Безліміт на місяць",
        int visits = 0,
        bool isUnlimited = true,
        int validityDays = 30,
        bool coversIndividualSessions = false)
    {
        var plan = MembershipPlan.Create(_tenant, planName, visits, isUnlimited, validityDays, priceKopecks: 180000, coversIndividualSessions ? PlanScope.Group | PlanScope.Individual : PlanScope.Group);
        return MembershipPurchase.Request(plan, new MembershipClientId(_clientId), DateTimeOffset.UtcNow);
    }

    private IMembershipPurchaseRepository PurchaseRepository(MembershipPurchase purchase)
    {
        var purchases = Substitute.For<IMembershipPurchaseRepository>();
        purchases.FindAsync(purchase.Id, _tenant, Arg.Any<CancellationToken>()).Returns(purchase);
        return purchases;
    }

    private static StudioTime StudioTime() => new(new ConfigurationBuilder().Build());

    // D52-X17a (#11261, layer 3) — «Зарахувати» of a late payment for a membership purchase: the credit event is a settlement, so the membership is granted — once, and not for a purchase that is still cancelled.
    private MembershipOnLateSettlementCreditedHandler CreditedHandler(MembershipPurchase purchase, IMembershipRepository memberships) =>
        new(PurchaseRepository(purchase), memberships, Substitute.For<IMembershipGiftRepository>(), StudioTime(), NullLogger<MembershipOnLateSettlementCreditedHandler>.Instance);

    private OutboxMessage CreditedMessage(MembershipPurchase purchase) =>
        Message(
            "FlowOS.Modules.Payments.Domain.Events.LateSettlementCredited",
            new LateSettlementCredited(_tenant, PaymentId.New(), MembershipPurchaseOrderId.For(purchase.Id.Value), new DateTimeOffset(2026, 11, 19, 10, 30, 0, TimeSpan.Zero)));

    [Fact]
    public async Task AKeptLatePayment_GrantsTheMembership_OfAPurchaseTheLapseReopened()
    {
        var purchase = Purchase();
        purchase.Cancel("membership_purchase.payment_failed", new DateTimeOffset(2026, 11, 19, 10, 30, 0, TimeSpan.Zero));
        purchase.ReinstateAfterLateSettlement();
        var memberships = MembershipRepository();

        await CreditedHandler(purchase, memberships).HandleAsync(CreditedMessage(purchase), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
        Assert.Equal(Created(memberships).Id, purchase.MembershipId);
    }

    [Fact]
    public async Task AKeptLatePayment_GrantsNothing_ForAPurchaseThatIsStillCancelled()
    {
        var purchase = Purchase();
        purchase.Cancel("membership_purchase.payment_failed", new DateTimeOffset(2026, 11, 19, 10, 30, 0, TimeSpan.Zero));
        var memberships = MembershipRepository();

        await CreditedHandler(purchase, memberships).HandleAsync(CreditedMessage(purchase), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
        await memberships.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    private static IMembershipRepository MembershipRepository() => Substitute.For<IMembershipRepository>();

    /// <summary>The membership the handler actually added — the only way to assert on what it built.</summary>
    private static Membership Created(IMembershipRepository memberships) =>
        (Membership)memberships.ReceivedCalls()
            .First(c => c.GetMethodInfo().Name == nameof(IMembershipRepository.AddAsync))
            .GetArguments()[0]!;
}
