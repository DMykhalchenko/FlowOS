using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #3737 — the money landed, so the client gets an ordinary Membership. The two things worth being
// paranoid about are both about MULTIPLICITY: at-least-once delivery must not grant a second membership
// for one payment, and a client who already holds one must still get another (stacking is allowed, owner
// ruling on #3642) — so "did a membership get created" is never a sufficient assertion here. Count them.
//
// Payloads are produced by SERIALIZING THE REAL PaymentCompleted event rather than hand-writing the JSON
// the handler expects: a fixture shaped to its own decoder stays green through a rename that breaks the
// live drain.
public sealed class MembershipOnPaymentCompletedHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _clientId = Guid.NewGuid();

    [Fact]
    public async Task PaidPurchase_CreatesTheMembership_AndRecordsItOnThePurchase()
    {
        var purchase = Purchase();
        var memberships = MembershipRepository();

        await Handler(purchase, memberships).HandleAsync(Message(purchase), CancellationToken.None);

        var created = Created(memberships);
        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
        Assert.Equal(created.Id, purchase.MembershipId);
    }

    // Every term is read from the purchase's FROZEN SNAPSHOT, never from the live plan — the plan can be
    // repriced or withdrawn between the click and the payment landing. Asserted field by field because a
    // handler that read the live plan would still produce a membership, just the wrong one.
    [Fact]
    public async Task TheMembership_CarriesThePurchaseSnapshotsTerms()
    {
        var purchase = Purchase(planName: "10 занять", visits: 10, isUnlimited: false, validityDays: 60);
        var memberships = MembershipRepository();

        await Handler(purchase, memberships).HandleAsync(Message(purchase), CancellationToken.None);

        var created = Created(memberships);
        Assert.Equal("10 занять", created.PlanName);
        Assert.Equal(10, created.RemainingVisits);
        Assert.False(created.IsUnlimited);
        Assert.Equal(new MembershipClientId(_clientId), created.ClientId);
        Assert.Equal(_tenant, created.TenantId);
        Assert.Equal(MembershipStatus.Active, created.Status);
    }

    // The validity window is counted INCLUSIVELY from the studio's today (#3733's MembershipValidity), so
    // a 60-day term ends 59 days after it starts. Computed from the same StudioTime the handler uses, not
    // from UtcNow: at 22:00 Kyiv those are different days, and hardcoding either would make this test fail
    // for three hours every evening rather than catch anything.
    [Fact]
    public async Task TheMembershipsWindow_RunsFromTheStudiosToday_Inclusively()
    {
        var purchase = Purchase(validityDays: 60);
        var memberships = MembershipRepository();
        var studioTime = new StudioTime(new ConfigurationBuilder().Build());

        await Handler(purchase, memberships, studioTime).HandleAsync(Message(purchase), CancellationToken.None);

        var created = Created(memberships);
        var today = DateOnly.FromDateTime(studioTime.Today);
        Assert.Equal(today, created.ValidFromDate);
        Assert.Equal(today.AddDays(59), created.ValidUntilDate);
    }

    // An unlimited plan has no visit balance to grant — Membership.Create holds RemainingVisits at 0 and
    // would REFUSE a count-based membership of 0 visits, so a handler that passed the raw snapshot count
    // through would throw on exactly the plan the founder sells most.
    [Fact]
    public async Task AnUnlimitedPlan_GrantsAnUnlimitedMembership_WithNoVisitBalance()
    {
        var purchase = Purchase(visits: 0, isUnlimited: true);
        var memberships = MembershipRepository();

        await Handler(purchase, memberships).HandleAsync(Message(purchase), CancellationToken.None);

        var created = Created(memberships);
        Assert.True(created.IsUnlimited);
        Assert.Equal(0, created.RemainingVisits);
    }

    // THE duplicate-delivery case. The outbox delivers at least once (ADR-0015), so this event WILL arrive
    // twice; the second must not hand the client a second entitlement. Asserted as a COUNT of AddAsync
    // calls — "the purchase is still Completed" would pass even if a second membership had been created
    // and then rejected by the aggregate, which is the failure this guards.
    [Fact]
    public async Task ARedeliveredEvent_CreatesNoSecondMembership()
    {
        var purchase = Purchase();
        var memberships = MembershipRepository();
        var handler = Handler(purchase, memberships);
        var message = Message(purchase);

        await handler.HandleAsync(message, CancellationToken.None);
        var firstMembershipId = purchase.MembershipId;
        await handler.HandleAsync(message, CancellationToken.None);

        await memberships.Received(1).AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
        Assert.Equal(firstMembershipId, purchase.MembershipId);
    }

    // Stacking is ALLOWED, not refused (owner ruling on #3642): a client who already holds an active
    // membership at this studio and buys another gets a SECOND one, and the one they already hold is not
    // touched.
    //
    // The assertion is that the handler NEVER ASKS what the client already holds — no read of the
    // membership repository at all. That is the behaviour "stacking is allowed" actually consists of, and
    // it is the only version of this test that can fail: stubbing an existing membership and then checking
    // a second one appeared would pass just as well against a handler that queried, found the existing
    // one, and topped it up instead, since the substitute's row is not the aggregate the handler wrote.
    [Fact]
    public async Task AClientsExistingMembership_IsNotEvenConsulted_SoAPurchaseAlwaysStacks()
    {
        var purchase = Purchase(planName: "10 занять", visits: 10, isUnlimited: false);
        var memberships = MembershipRepository();

        await Handler(purchase, memberships).HandleAsync(Message(purchase), CancellationToken.None);

        var created = Created(memberships);
        Assert.Equal("10 занять", created.PlanName);
        Assert.Equal(10, created.RemainingVisits);

        await memberships.DidNotReceive().GetByClientAsync(
            Arg.Any<TenantId>(), Arg.Any<MembershipClientId>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
        await memberships.DidNotReceive().CountByClientAsync(
            Arg.Any<TenantId>(), Arg.Any<MembershipClientId>(), Arg.Any<CancellationToken>());
        await memberships.DidNotReceive().FindAsync(
            Arg.Any<MembershipId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    // Every consumer sees every payment. A booking's subject ref must be read as "not mine" and left
    // entirely alone — mis-parsing it would grant a membership to someone who bought a class.
    [Fact]
    public async Task ABookingsPayment_IsNotMine_AndIsIgnored()
    {
        var purchase = Purchase();
        var memberships = MembershipRepository();
        var purchases = PurchaseRepository(purchase);

        var message = OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Payments.Domain.Events.PaymentCompleted",
            JsonSerializer.Serialize(new PaymentCompleted(
                _tenant, PaymentId.New(), BookingPaymentOrderId.For(Guid.NewGuid()), DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

        await Handler(purchase, memberships, purchases: purchases).HandleAsync(message, CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
        await memberships.DidNotReceive().AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
        await purchases.DidNotReceive().FindAsync(Arg.Any<MembershipPurchaseId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    // A completion racing a failure/expiry notice, or a provider settling after our expiry window.
    // MembershipPurchase.Complete THROWS on a cancelled purchase, and an outbox handler that throws jams
    // this row's retries forever — so the refusal is honoured as a no-op. No membership is granted: the
    // client is owed the money back, which is the refund path in Payments.
    [Fact]
    public async Task ACancelledPurchase_GrantsNoMembership_AndDoesNotThrow()
    {
        var purchase = Purchase();
        purchase.Cancel("membership_purchase.payment_expired", DateTimeOffset.UtcNow);
        var memberships = MembershipRepository();

        await Handler(purchase, memberships).HandleAsync(Message(purchase), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
        await memberships.DidNotReceive().AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
    }

    // The membership and the purchase's record of it must land in ONE transaction — both repositories
    // resolve the same scoped MembershipsDbContext, so exactly one SaveChanges commits both. Pinned as a
    // test because the alternative fails INVISIBLY: a crash between two saves leaves a membership the
    // purchase does not know about, and the redelivery that follows creates a second one.
    [Fact]
    public async Task BothAggregates_AreSavedInASingleTransaction()
    {
        var purchase = Purchase();
        var memberships = MembershipRepository();
        var purchases = PurchaseRepository(purchase);

        await Handler(purchase, memberships, purchases: purchases).HandleAsync(Message(purchase), CancellationToken.None);

        await purchases.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await memberships.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #3737's most expensive near-miss, found in review. A payment's ProviderOrderRef equals the subject
    // ref only for the FIRST attempt; a RETRY — minted whenever the previous attempt expired or failed —
    // carries a ":retry:<hex>" suffix (#3655). A first checkout expiring is ORDINARY (PaymentExpiryWorker
    // flips Pending → Expired on a timer), so the client pressing pay again is the common path, not an
    // edge case. Parsing the raw tail as a Guid read that successful retry as "not mine": money taken,
    // silence, no membership, purchase left Requested forever.
    [Fact]
    public async Task APaymentOnARetryAttempt_StillGrantsTheMembership()
    {
        var purchase = Purchase();
        var memberships = MembershipRepository();
        var retryRef = LiqPayAttemptReference.NewRetryRef(MembershipPurchaseOrderId.For(purchase.Id.Value));

        var message = OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Payments.Domain.Events.PaymentCompleted",
            JsonSerializer.Serialize(new PaymentCompleted(_tenant, PaymentId.New(), retryRef, DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

        await Handler(purchase, memberships).HandleAsync(message, CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
        Assert.Equal(Created(memberships).Id, purchase.MembershipId);
    }

    // The control for the test above: a retry ref minted under a DIFFERENT subject must still read as "not
    // mine". Otherwise "accepts retries" could pass by the parser having simply become permissive — which
    // would be the worse bug, granting a membership off a booking's payment.
    [Fact]
    public async Task ARetryAttemptOnABookingsPayment_IsStillNotMine()
    {
        var purchase = Purchase();
        var memberships = MembershipRepository();
        var retryRef = LiqPayAttemptReference.NewRetryRef(BookingPaymentOrderId.For(Guid.NewGuid()));

        var message = OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Payments.Domain.Events.PaymentCompleted",
            JsonSerializer.Serialize(new PaymentCompleted(_tenant, PaymentId.New(), retryRef, DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

        await Handler(purchase, memberships).HandleAsync(message, CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
        await memberships.DidNotReceive().AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
    }

    // The window follows the PAYMENT's day, not the day the outbox happened to drain. A payment landing at
    // 23:58 Kyiv whose row drains after midnight (a retry after a transient failure; OutboxDrainer allows
    // 5 attempts) must not issue a one-day pass for TOMORROW, unusable for the class it was bought for.
    [Fact]
    public async Task TheWindowFollowsThePaymentsDay_NotTheDrainsDay()
    {
        var purchase = Purchase(validityDays: 1);
        var memberships = MembershipRepository();
        var studioTime = new StudioTime(new ConfigurationBuilder().Build());
        // Yesterday, late in the studio's evening — a drain that runs today must not move the window.
        var paidAt = studioTime.StartOfDay(studioTime.Today.AddDays(-1)).AddHours(23).AddMinutes(58);

        var message = OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Payments.Domain.Events.PaymentCompleted",
            JsonSerializer.Serialize(new PaymentCompleted(
                _tenant, PaymentId.New(), MembershipPurchaseOrderId.For(purchase.Id.Value), paidAt)),
            DateTimeOffset.UtcNow);

        await Handler(purchase, memberships, studioTime).HandleAsync(message, CancellationToken.None);

        var created = Created(memberships);
        var paidDay = DateOnly.FromDateTime(studioTime.ToDisplay(paidAt).Date);
        Assert.Equal(paidDay, created.ValidFromDate);
        Assert.Equal(paidDay, created.ValidUntilDate);
        Assert.NotEqual(DateOnly.FromDateTime(studioTime.Today), created.ValidFromDate);
    }

    // A purchase this tenant does not have — a stale event, or a subject ref that parses but names nothing.
    // Nothing to grant, and nothing to fail over.
    [Fact]
    public async Task AnUnknownPurchase_IsIgnored()
    {
        var memberships = MembershipRepository();
        var purchases = Substitute.For<IMembershipPurchaseRepository>();
        purchases.FindAsync(Arg.Any<MembershipPurchaseId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns((MembershipPurchase?)null);

        await Handler(Purchase(), memberships, purchases: purchases)
            .HandleAsync(Message(Purchase()), CancellationToken.None);

        await memberships.DidNotReceive().AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
    }

    // D52-X39 (#11551) — a gift purchase pays for a membership of ANOTHER person: the payer gets none, one gift is issued from the snapshot, dated by the payment, and saved with the purchase.
    [Fact]
    public async Task AGiftPurchase_IssuesTheGift_AndGivesThePayerNoMembership()
    {
        var purchase = GiftPurchase();
        var memberships = MembershipRepository();
        var purchases = PurchaseRepository(purchase);
        var gifts = Substitute.For<IMembershipGiftRepository>();
        var message = Message(purchase);

        await Handler(purchase, memberships, purchases: purchases, gifts: gifts).HandleAsync(message, CancellationToken.None);

        await memberships.DidNotReceive().AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
        var gift = (MembershipGift)Assert.Single(gifts.ReceivedCalls()).GetArguments()[0]!;
        Assert.Equal(GiftState.Issued, gift.State);
        Assert.Equal(_tenant, gift.TenantId);
        Assert.Equal(purchase.Id.Value, gift.PurchaseId);
        Assert.Equal("Марія", gift.RecipientName);
        // The studio's calendar day of the payment, six months on, to its last second.
        var studio = new StudioTime(new ConfigurationBuilder().Build());
        Assert.Equal(studio.EndOfDayExclusive(studio.ToDisplay(gift.IssuedAt).Date.AddMonths(6)).AddSeconds(-1), gift.ValidUntil);
        Assert.Equal(JsonSerializer.Deserialize<PaymentCompleted>(message.Payload)!.OccurredAt, gift.IssuedAt);
        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
        Assert.Equal(gift.Id, purchase.GiftId);
        Assert.Null(purchase.MembershipId);
        await purchases.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // D52-X39b — money a person confirmed by hand is recorded on the gift; a provider's confirmation names nobody.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGiftRecordsWhoConfirmedByHand(bool byHand)
    {
        var purchase = GiftPurchase();
        var gifts = Substitute.For<IMembershipGiftRepository>();
        Guid? person = byHand ? Guid.NewGuid() : null;
        var accepted = new PaymentAccepted(
            _tenant, PaymentId.New(), MembershipPurchaseOrderId.For(purchase.Id.Value), "cash", Asked, null,
            person is { } id ? new PlatformActorId(id) : null);
        var message = OutboxMessage.For(_tenant, typeof(PaymentAccepted).FullName!, JsonSerializer.Serialize(accepted), Asked);
        var handler = new MembershipOnPaymentAcceptedHandler(
            PurchaseRepository(purchase), MembershipRepository(), gifts, new StudioTime(new ConfigurationBuilder().Build()), NullLogger<MembershipOnPaymentAcceptedHandler>.Instance);

        await handler.HandleAsync(message, CancellationToken.None);

        var gift = (MembershipGift)Assert.Single(gifts.ReceivedCalls()).GetArguments()[0]!;
        Assert.Equal(person, gift.ConfirmedBy?.Value);
    }

    [Fact]
    public async Task ARedeliveredSettlementOfAGift_IssuesNoSecondGift()
    {
        var purchase = GiftPurchase();
        var gifts = Substitute.For<IMembershipGiftRepository>();
        var handler = Handler(purchase, MembershipRepository(), gifts: gifts);
        var message = Message(purchase);

        await handler.HandleAsync(message, CancellationToken.None);
        await handler.HandleAsync(message, CancellationToken.None);

        await gifts.Received(1).AddAsync(Arg.Any<MembershipGift>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MoneyOnACancelledGiftPurchase_IssuesNothing()
    {
        var purchase = GiftPurchase();
        purchase.Cancel("membership_purchase.payment_expired", Asked);
        var gifts = Substitute.For<IMembershipGiftRepository>();

        await Handler(purchase, MembershipRepository(), gifts: gifts).HandleAsync(Message(purchase), CancellationToken.None);

        await gifts.DidNotReceive().AddAsync(Arg.Any<MembershipGift>(), Arg.Any<CancellationToken>());
        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
    }

    private static readonly DateTimeOffset Asked = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    private MembershipPurchase GiftPurchase()
    {
        var plan = MembershipPlan.Create(_tenant, "8 занять", 8, false, 60, priceKopecks: 160000, giftValidMonths: 6);
        return MembershipPurchase.RequestGift(plan, new MembershipClientId(_clientId), PlatformActorId.New(), "Марія", null, Asked);
    }

    private MembershipPurchase Purchase(
        string planName = "Безліміт на місяць",
        int visits = 0,
        bool isUnlimited = true,
        int validityDays = 30)
    {
        var plan = MembershipPlan.Create(_tenant, planName, visits, isUnlimited, validityDays, priceKopecks: 180000);
        return MembershipPurchase.Request(plan, new MembershipClientId(_clientId), DateTimeOffset.UtcNow);
    }

    private OutboxMessage Message(MembershipPurchase purchase) =>
        OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Payments.Domain.Events.PaymentCompleted",
            JsonSerializer.Serialize(new PaymentCompleted(
                _tenant, PaymentId.New(), MembershipPurchaseOrderId.For(purchase.Id.Value), DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    private MembershipOnPaymentCompletedHandler Handler(
        MembershipPurchase purchase,
        IMembershipRepository memberships,
        StudioTime? studioTime = null,
        IMembershipPurchaseRepository? purchases = null,
        IMembershipGiftRepository? gifts = null) =>
        new(purchases ?? PurchaseRepository(purchase),
            memberships,
            gifts ?? Substitute.For<IMembershipGiftRepository>(),
            studioTime ?? new StudioTime(new ConfigurationBuilder().Build()),
            NullLogger<MembershipOnPaymentCompletedHandler>.Instance);

    private IMembershipPurchaseRepository PurchaseRepository(MembershipPurchase purchase)
    {
        var purchases = Substitute.For<IMembershipPurchaseRepository>();
        purchases.FindAsync(purchase.Id, _tenant, Arg.Any<CancellationToken>()).Returns(purchase);
        return purchases;
    }

    private static IMembershipRepository MembershipRepository() => Substitute.For<IMembershipRepository>();

    /// <summary>The membership the handler actually added — the only way to assert on what it built.</summary>
    private static Membership Created(IMembershipRepository memberships) =>
        (Membership)memberships.ReceivedCalls()
            .First(c => c.GetMethodInfo().Name == nameof(IMembershipRepository.AddAsync))
            .GetArguments()[0]!;
}
