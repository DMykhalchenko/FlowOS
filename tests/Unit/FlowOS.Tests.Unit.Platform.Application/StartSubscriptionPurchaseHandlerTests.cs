using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #4477/#4531 (DEC-093) — the purchase path for the ONE paid tier, priced by BillingPeriod. Creates the
// subject's Subscription row AT that period and returns the signed hosted-capture request — or, for a
// subject whose subscription has LAPSED, re-arms the row they already have (#5364, BeginResubscription). The Capture-success composition with
// ReconcileBillingWebhookHandler is proved separately below, exercising the entitlement gate end-to-end.
public sealed class StartSubscriptionPurchaseHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId Buyer = new(Guid.Parse("7c1b0c7e-6b5e-4f2a-9a44-1f6c2d9b8e10"));
    private static readonly DateTimeOffset Now = new(2026, 8, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly SubscriptionChargeOptions Options = new("FlowOS Pro", "https://flowos/platform/billing/callback");

    [Fact]
    public async Task Month_CreatesATrialingSubscription_AtTheChosenPeriod()
    {
        var subs = new FakeSubscriptionRepository();
        var handler = Handler(subs);

        await handler.HandleAsync(new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), Now, CancellationToken.None);

        var stored = Assert.Single(subs.Stored);
        Assert.Equal(SubscriptionPlan.Pro, stored.Plan);
        Assert.Equal(BillingPeriod.Month, stored.Period);
        Assert.Equal(SubscriptionStatus.Trialing, stored.Status);
        Assert.Equal(1, subs.SaveCount);
    }

    // Subject is a Studio (see field above), so this prices at the Studio rate (#4537).
    [Theory]
    [InlineData(BillingPeriod.Month, 1500)]
    [InlineData(BillingPeriod.SixMonth, 8100)]
    [InlineData(BillingPeriod.Year, 15000)]
    public async Task ReturnsAHostedCaptureRequest_PricedAtThePeriodsAmount(BillingPeriod period, decimal expectedUah)
    {
        var subs = new FakeSubscriptionRepository();
        var provider = new RecordingProvider();
        var handler = Handler(subs, provider);

        var checkout = await handler.HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, period, "https://flowos/return", Shown, Buyer), Now, CancellationToken.None);

        Assert.Equal("https://acquirer.example/checkout", checkout.Url);
        Assert.Equal("data", checkout.FormFields["data"]);
        Assert.Equal("sig", checkout.FormFields["signature"]);
        Assert.NotNull(provider.CapturedContext);
        Assert.Equal(Money.FromUah(expectedUah), provider.CapturedContext!.Amount);
        Assert.Equal("https://flowos/return", provider.CapturedContext.ResultUrl);
        Assert.True(BillingOrderReference.TryParse(provider.CapturedContext.OrderId, out var order));
        Assert.Equal(BillingChargePurpose.Capture, order.Purpose);
        Assert.Equal(Subject, order.Subject);
    }

    // #4537 — a Practitioner subject must price and pay a DIFFERENT (lower) amount than a Studio one at the
    // same period, proving the two tables cannot collapse into each other.
    [Theory]
    [InlineData(BillingPeriod.Month, 500)]
    [InlineData(BillingPeriod.SixMonth, 2700)]
    [InlineData(BillingPeriod.Year, 5000)]
    public async Task APractitionerSubject_IsPricedAtTheLowerPractitionerRate_NotTheStudioOne(BillingPeriod period, decimal expectedUah)
    {
        var practitioner = SubscriptionSubject.Practitioner(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());
        var subs = new FakeSubscriptionRepository();
        var provider = new RecordingProvider();
        var handler = Handler(subs, provider);

        await handler.HandleAsync(
            new StartSubscriptionPurchaseCommand(practitioner, period, null, Shown, Buyer), Now, CancellationToken.None);

        Assert.Equal(Money.FromUah(expectedUah), provider.CapturedContext!.Amount);
    }

    // #5364 — refused only while Pro is actually LIVE. A subject who holds it has nothing to buy here.
    [Fact]
    public async Task ASubjectWhoseSubscriptionStillGrantsPro_IsRefused()
    {
        // #11972 — a PASTDUE subscription (owner ruling 1, 02.12): Pro is live but the debt comes first. A live trial or a paid
        // subscription may extend (its own tests below).
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-40), TimeSpan.FromDays(14));
        existing.Activate(Now.AddDays(-40), Now.AddDays(-2));
        existing.AttachPaymentMethod(BillingPaymentMethodId.New(), Now.AddDays(-40));
        existing.BeginCharge("renewal-1", BillingChargePurpose.Renewal, Now.AddDays(-2));
        existing.RecordChargeFailure(Now.AddDays(-2), new DunningPolicy(3, [TimeSpan.FromDays(1), TimeSpan.FromDays(3)]));
        var subs = new FakeSubscriptionRepository(existing);
        var handler = Handler(subs);

        Assert.True(existing.GrantsPro(Now)); // the premise, stated rather than assumed

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.already_exists", ex.Message);
        Assert.Single(subs.Stored); // nothing new was added
    }

    // #5364 — the defect this issue is about, from the handler's side. Every one of these grants nothing,
    // and each was refused `already_exists` before, which left the subject no path to Pro on ANY surface:
    // the plans page said they were already subscribed, «Підписка» offered no action, and the handler
    // refused even a direct call. The row is re-armed at the newly chosen period instead of refused.
    [Theory]
    [InlineData("suspended")]
    [InlineData("cancelled")]
    [InlineData("trial-expired")]
    public async Task ALapsedSubject_ReArmsTheSameRow_AtTheNewlyChosenPeriod(string how)
    {
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-30), TimeSpan.FromDays(14));
        switch (how)
        {
            case "suspended": existing.Activate(Now.AddDays(-20), Now.AddDays(-10)); existing.MarkPastDue(Now.AddDays(-9)); existing.Suspend(Now.AddDays(-8)); break;
            case "cancelled": existing.Cancel(Now.AddDays(-8)); break;
            case "trial-expired": existing.ExpireTrial(Now.AddDays(-15)); break;
        }

        Assert.False(existing.GrantsPro(Now)); // the premise, stated rather than assumed

        var subs = new FakeSubscriptionRepository(existing);
        var handler = Handler(subs);

        await handler.HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Year, null, Shown, Buyer), Now, CancellationToken.None);

        var row = Assert.Single(subs.Stored); // re-armed, never a second row for the same subject
        Assert.Equal(BillingPeriod.Year, row.Period);

        // It lands on Suspended, NOT on a fresh bridge trial: re-arming is repeatable, so a trial here would
        // hand out unlimited free Pro a day at a time. The capture callback stays the only door to Pro.
        Assert.Equal(SubscriptionStatus.Suspended, row.Status);
        Assert.False(row.GrantsPro(Now));
        Assert.Null(row.CancelledAt);
    }

    // The second contract is recorded, and the first is still readable. Without this the resubscription
    // would either be refused by RecordTermsAcceptance or silently overwrite what the first buyer accepted.
    [Fact]
    public async Task ALapsedSubjectsRepurchase_RecordsTheNewAcceptance_AndKeepsTheOriginalOne()
    {
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-30), TimeSpan.FromDays(14));
        existing.RecordTermsAcceptance([Offer, RefundPolicy], "the-first-order", Now.AddDays(-30));
        existing.ExpireTrial(Now.AddDays(-15));

        var subs = new FakeSubscriptionRepository(existing);
        await Handler(subs).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), Now, CancellationToken.None);

        var row = Assert.Single(subs.Stored);
        Assert.Contains(row.AcceptedTerms, d => d.AcceptanceOrderId == "the-first-order");
        Assert.NotEqual("the-first-order", row.TermsAcceptanceOrderId);
        Assert.NotEmpty(row.CurrentAcceptedTerms);
        Assert.All(row.CurrentAcceptedTerms, d => Assert.Equal(row.TermsAcceptanceOrderId, d.AcceptanceOrderId));
    }

    // The DoD's own end-to-end requirement: purchasing a period, then the hosted-capture callback
    // succeeding, must compose with ProEntitlementQuery (what PaymentProviderConnectionsClient.IsProAsync
    // reads, #4337) flipping true — proving the purchase path and the entitlement gate agree on one state.
    [Fact]
    public async Task PurchaseThenSuccessfulCapture_UnlocksIsProAsync_ForTheSameSubject()
    {
        var subs = new FakeSubscriptionRepository();
        var methods = new FakeBillingPaymentMethodRepository();
        var provider = new RecordingProvider();
        var purchase = Handler(subs, provider);

        var request = await purchase.HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.SixMonth, null, Shown, Buyer), Now, CancellationToken.None);

        // The bridge trial already grants entitlement on its own (Subscription.GrantsPro, unchanged by
        // this task) — so the composition this proves is what the trial CANNOT: a payment method attached
        // and the subscription moved to Active, both driven by the SAME capture success this purchase
        // requested. Before the capture, neither has happened yet.
        var stored = Assert.Single(subs.Stored);
        Assert.Equal(SubscriptionStatus.Trialing, stored.Status);
        Assert.Null(stored.PaymentMethodId);

        // #4591 — the gate is given THIS test's clock. Before that was possible it read the wall clock, and
        // since the bridge trial is one day long, the assertion below silently became "was this suite run
        // within 24h of 2026-08-26T12:00Z" — true for a day, false forever after, and main went red at the
        // crossing with no commit involved. The line is also its own control: the pinned moment is now in
        // the real past, so it can only pass if the injected clock actually reaches GrantsPro, and the gap
        // only widens with time.
        var entitlements = new ProEntitlementQuery(subs, new FakeTimeProvider(Now));
        Assert.True(await entitlements.IsProAsync(new TenantId(Subject.Id), CancellationToken.None)); // via the trial, not yet a card

        // The other side of the same boundary, which is what makes the injected clock worth having: one
        // second past TrialEndsAt the trial stops granting Pro. Asserted here rather than left implicit,
        // because a trial that never expires and a clock that is never read look identical from the line above.
        var afterTrial = new ProEntitlementQuery(subs, new FakeTimeProvider(Now.AddDays(1).AddSeconds(1)));
        Assert.False(await afterTrial.IsProAsync(new TenantId(Subject.Id), CancellationToken.None));

        var reconcile = new ReconcileBillingWebhookHandler(
            new AcceptAllSignatureVerifier(),
            new LiqPayBillingCallbackTranslator(new BillingReconcileOptions(AllowSandboxSuccess: false)),
            new StubTokenHasher(), subs, methods, new FakeCallbackLog());

        Assert.True(BillingOrderReference.TryParse(provider.CapturedContext!.OrderId, out var order));
        // Captured BEFORE the call: the reconcile core stamps its own DateTimeOffset.UtcNow (not the test's
        // fixed Now), so this is a lower bound the actual periodEnd must be at or after.
        var beforeReconcile = DateTimeOffset.UtcNow;
        await reconcile.ReconcileResultAsync(
            new BillingCallbackResult(order.ToOrderId(), "success", BillingChargeOutcome.Success, "tok_new", "50", "Visa"),
            CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, stored.Status);
        Assert.NotNull(stored.PaymentMethodId);
        // Six-month period advances CurrentPeriodEndsAt six months out, not one (#4531's own regression).
        Assert.True(stored.CurrentPeriodEndsAt >= beforeReconcile.AddMonths(6));
        Assert.True(stored.CurrentPeriodEndsAt < beforeReconcile.AddMonths(7));
        // Now Active, so entitlement no longer depends on the trial window at all — proved by asking with
        // the clock set PAST the trial end, the exact moment that returned false a few lines above.
        Assert.True(await afterTrial.IsProAsync(new TenantId(Subject.Id), CancellationToken.None));
    }

    // DEC-429 — the callback has no signed-in person: the card it saves carries whoever started the order, here for a SPACE.
    [Theory]
    [InlineData(false, BillingPaymentMethodStatus.Active)]
    // #12068 — the buyer deleted the account while the result was on its way: the erasure has already run, so the card is never usable.
    [InlineData(true, BillingPaymentMethodStatus.Revoked)]
    public async Task TheCardAPaidOrderSaves_BelongsToWhoStartedIt(bool deletedMeanwhile, BillingPaymentMethodStatus expected)
    {
        var subs = new FakeSubscriptionRepository();
        var methods = new FakeBillingPaymentMethodRepository { DeletedAccount = deletedMeanwhile ? Buyer : null };
        var provider = new RecordingProvider();
        await Handler(subs, provider).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), Now, CancellationToken.None);
        var reconcile = new ReconcileBillingWebhookHandler(
            new AcceptAllSignatureVerifier(),
            new LiqPayBillingCallbackTranslator(new BillingReconcileOptions(AllowSandboxSuccess: false)),
            new StubTokenHasher(), subs, methods, new FakeCallbackLog());

        await reconcile.ReconcileResultAsync(
            new BillingCallbackResult(provider.CapturedContext!.OrderId, "success", BillingChargeOutcome.Success, "tok_new", "50", "Visa"),
            CancellationToken.None);

        var card = Assert.Single(methods.Stored);
        Assert.Equal(Buyer, card.SavedBy);
        Assert.Equal(expected, card.Status);
        Assert.Equal(deletedMeanwhile ? string.Empty : "tok_new", card.Token.Value);
    }

    // #12068 — a deleted buyer's late result on a subscription that has a card keeps that card; the saved one stays unused.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACardSavedRevoked_NeverReplacesTheSubscriptionsCard(bool deletedMeanwhile)
    {
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-6), TimeSpan.FromDays(14));
        var working = BillingPaymentMethodId.New();
        existing.AttachPaymentMethod(working, Now.AddDays(-5));
        var subs = new FakeSubscriptionRepository(existing);
        var methods = new FakeBillingPaymentMethodRepository { DeletedAccount = deletedMeanwhile ? Buyer : null };
        var provider = new RecordingProvider();
        await Handler(subs, provider).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), Now, CancellationToken.None);
        var reconcile = new ReconcileBillingWebhookHandler(
            new AcceptAllSignatureVerifier(),
            new LiqPayBillingCallbackTranslator(new BillingReconcileOptions(AllowSandboxSuccess: false)),
            new StubTokenHasher(), subs, methods, new FakeCallbackLog());

        await reconcile.ReconcileResultAsync(
            new BillingCallbackResult(provider.CapturedContext!.OrderId, "success", BillingChargeOutcome.Success, "tok_new", "50", "Visa"),
            CancellationToken.None);

        var card = Assert.Single(methods.Stored);
        Assert.Equal(deletedMeanwhile ? working : card.Id, existing.PaymentMethodId);
    }

    // #11972 (owner, 02.12: «якщо Pro діє, його можна продовжити») — a running no-card trial buys on the same row: still Trialing
    // (Pro stays live until the capture), the chosen period only remembered, and an Extension capture requested.
    [Fact]
    public async Task ARunningNoCardTrial_CanBuy_AsAnExtension_OnTheSameRow()
    {
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-6), TimeSpan.FromDays(14));
        var subs = new FakeSubscriptionRepository(existing);
        var provider = new RecordingProvider();

        await Handler(subs, provider).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Year, null, Shown, Buyer), Now, CancellationToken.None);

        var row = Assert.Single(subs.Stored);
        Assert.Same(existing, row);
        Assert.Equal(SubscriptionStatus.Trialing, row.Status);
        Assert.Equal(BillingPeriod.Year, row.PendingExtensionPeriod);
        Assert.Equal(Money.FromUah(15000), provider.CapturedContext!.Amount);
        Assert.True(BillingOrderReference.TryParse(provider.CapturedContext.OrderId, out var order));
        Assert.Equal(BillingChargePurpose.Extension, order.Purpose);
    }

    // A carded trial may extend too (the rule says «with or without a card»).
    [Fact]
    public async Task ACardedTrial_CanBuyAnExtension()
    {
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-6), TimeSpan.FromDays(14));
        existing.AttachPaymentMethod(BillingPaymentMethodId.New(), Now.AddDays(-1));
        var provider = new RecordingProvider();

        await Handler(new FakeSubscriptionRepository(existing), provider).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), Now, CancellationToken.None);

        Assert.True(BillingOrderReference.TryParse(provider.CapturedContext!.OrderId, out var order));
        Assert.Equal(BillingChargePurpose.Extension, order.Purpose);
    }

    // The whole path for a trial: buy, the capture succeeds, and the paid period starts at the trial's end, not at the capture.
    // The reconcile reads the real clock, so the trial is placed in 2099 to keep its end after it.
    [Fact]
    public async Task BuyDuringTheTrial_ThenCapture_StartsThePaidPeriodAtTheTrialEnd()
    {
        var trialStart = new DateTimeOffset(2099, 3, 1, 9, 0, 0, TimeSpan.Zero);
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, trialStart, TimeSpan.FromDays(14));
        var trialEnd = existing.TrialEndsAt!.Value;
        var subs = new FakeSubscriptionRepository(existing);
        var provider = new RecordingProvider();

        await Handler(subs, provider).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.SixMonth, null, Shown, Buyer), trialStart.AddDays(5), CancellationToken.None);
        await Capture(subs, provider);

        Assert.Equal(SubscriptionStatus.Active, existing.Status);
        Assert.NotNull(existing.PaymentMethodId);
        Assert.Equal(trialEnd.AddMonths(6), existing.CurrentPeriodEndsAt);
        Assert.Equal(trialEnd.AddMonths(6), existing.NextChargeAt);
        Assert.Null(existing.PendingExtensionPeriod);
    }

    // The same for a paid subscription: the extension starts at the current end, and the next charge moves with it.
    [Fact]
    public async Task ExtendAnActiveSubscription_ThenCapture_AddsThePeriodToTheCurrentEnd()
    {
        var periodEnd = new DateTimeOffset(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, periodEnd.AddMonths(-2), TimeSpan.FromDays(14));
        existing.Activate(periodEnd.AddMonths(-1), periodEnd);
        var subs = new FakeSubscriptionRepository(existing);
        var provider = new RecordingProvider();

        await Handler(subs, provider).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Year, null, Shown, Buyer), periodEnd.AddDays(-10), CancellationToken.None);
        await Capture(subs, provider);

        Assert.Equal(SubscriptionStatus.Active, existing.Status);
        Assert.Equal(periodEnd.AddMonths(12), existing.CurrentPeriodEndsAt);
        Assert.Equal(periodEnd.AddMonths(12), existing.NextChargeAt);
        Assert.Equal(BillingPeriod.Year, existing.Period);
    }

    // Review of #11985 — the scheduler's renewal was issued while the extension checkout was open, and the extension's capture
    // lands FIRST. Both were paid, so the renewal's period is added after the extended end, not from now.
    [Fact]
    public async Task ARenewalThatLandsAfterTheExtension_AddsItsPeriodAfterTheExtendedEnd()
    {
        var periodEnd = new DateTimeOffset(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, periodEnd.AddMonths(-2), TimeSpan.FromDays(14));
        existing.Activate(periodEnd.AddMonths(-1), periodEnd);
        existing.AttachPaymentMethod(BillingPaymentMethodId.New(), periodEnd.AddMonths(-1));
        var subs = new FakeSubscriptionRepository(existing);
        var provider = new RecordingProvider();

        await Handler(subs, provider).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), periodEnd.AddDays(-1), CancellationToken.None);
        var renewalOrder = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month).ToOrderId();
        existing.BeginCharge(renewalOrder, BillingChargePurpose.Renewal, periodEnd);

        await Capture(subs, provider);
        Assert.Equal(periodEnd.AddMonths(1), existing.CurrentPeriodEndsAt);
        await Callback(subs, renewalOrder, BillingChargeOutcome.Success);

        Assert.Equal(periodEnd.AddMonths(2), existing.CurrentPeriodEndsAt);
        Assert.Equal(SubscriptionStatus.Active, existing.Status);
    }

    // The same order for a FAILED renewal: the time is already paid ahead, so it is not a debt — no PastDue.
    [Fact]
    public async Task ARenewalThatFailsAfterTheExtension_IsNotADebt()
    {
        var periodEnd = new DateTimeOffset(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, periodEnd.AddMonths(-2), TimeSpan.FromDays(14));
        existing.Activate(periodEnd.AddMonths(-1), periodEnd);
        existing.AttachPaymentMethod(BillingPaymentMethodId.New(), periodEnd.AddMonths(-1));
        var subs = new FakeSubscriptionRepository(existing);
        var provider = new RecordingProvider();

        await Handler(subs, provider).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), periodEnd.AddDays(-1), CancellationToken.None);
        var renewalOrder = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month).ToOrderId();
        existing.BeginCharge(renewalOrder, BillingChargePurpose.Renewal, periodEnd);

        await Capture(subs, provider);
        await Callback(subs, renewalOrder, BillingChargeOutcome.Failure);

        Assert.Equal(SubscriptionStatus.Active, existing.Status);
        Assert.Equal(periodEnd.AddMonths(1), existing.CurrentPeriodEndsAt);
        Assert.Null(existing.ChargeInitiatedAt);
    }

    // A carded trial: the scheduler's conversion was in flight, the extension lands first and activates the row; the conversion's
    // success then still grants its period, after the extended one.
    [Fact]
    public async Task AConversionThatLandsAfterTheExtension_IsNotDropped()
    {
        var trialStart = new DateTimeOffset(2099, 3, 1, 9, 0, 0, TimeSpan.Zero);
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, trialStart, TimeSpan.FromDays(14));
        var trialEnd = existing.TrialEndsAt!.Value;
        existing.AttachPaymentMethod(BillingPaymentMethodId.New(), trialStart);
        var subs = new FakeSubscriptionRepository(existing);
        var provider = new RecordingProvider();

        await Handler(subs, provider).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), trialEnd.AddHours(-1), CancellationToken.None);
        var conversionOrder = BillingOrderReference.New(BillingChargePurpose.Conversion, Subject, BillingPeriod.Month).ToOrderId();
        existing.BeginCharge(conversionOrder, BillingChargePurpose.Conversion, trialEnd);

        await Capture(subs, provider);
        Assert.Equal(trialEnd.AddMonths(1), existing.CurrentPeriodEndsAt);
        await Callback(subs, conversionOrder, BillingChargeOutcome.Success);

        Assert.Equal(trialEnd.AddMonths(2), existing.CurrentPeriodEndsAt);
    }

    // #12368 — two checkouts open at once: what is granted is the period of the order that was PAID, not of the one opened last.
    [Theory]
    [InlineData(BillingPeriod.Month, BillingPeriod.Year)]
    [InlineData(BillingPeriod.Year, BillingPeriod.Month)]
    public async Task AnExtensionGrantsThePeriodOfThePaidOrder_NotOfTheLastOneOpened(BillingPeriod paid, BillingPeriod openedAfter)
    {
        var periodEnd = new DateTimeOffset(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.SixMonth, periodEnd.AddMonths(-2), TimeSpan.FromDays(14));
        existing.Activate(periodEnd.AddMonths(-1), periodEnd);
        var subs = new FakeSubscriptionRepository(existing);
        var provider = new RecordingProvider();

        await Handler(subs, provider).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, paid, null, Shown, Buyer), periodEnd.AddDays(-2), CancellationToken.None);
        var paidOrder = provider.CapturedContext!.OrderId;
        await Handler(subs, provider).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, openedAfter, null, Shown, Buyer), periodEnd.AddDays(-1), CancellationToken.None);

        await Pay(subs, paidOrder);

        Assert.Equal(periodEnd.AddMonths(paid.Months()), existing.CurrentPeriodEndsAt);
        Assert.Equal(paid, existing.Period);
    }

    [Theory]
    [InlineData(BillingPeriod.Month, BillingPeriod.Year)]
    [InlineData(BillingPeriod.Year, BillingPeriod.Month)]
    public async Task AResubscriptionGrantsThePeriodOfThePaidOrder(BillingPeriod paid, BillingPeriod openedAfter)
    {
        var past = new DateTimeOffset(2020, 1, 1, 9, 0, 0, TimeSpan.Zero);
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, past, TimeSpan.FromDays(14));
        existing.ExpireTrial(past.AddDays(15));
        var subs = new FakeSubscriptionRepository(existing);
        var provider = new RecordingProvider();

        await Handler(subs, provider).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, paid, null, Shown, Buyer), past.AddDays(20), CancellationToken.None);
        var paidOrder = provider.CapturedContext!.OrderId;
        await Handler(subs, provider).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, openedAfter, null, Shown, Buyer), past.AddDays(21), CancellationToken.None);

        await Pay(subs, paidOrder);

        Assert.Equal(SubscriptionStatus.Active, existing.Status);
        Assert.Equal(paid, existing.Period);
    }

    // #12369 — a trial that ended with its conversion charge unanswered: buying again would drop the marker and charge twice.
    [Fact]
    public async Task AResubscriptionIsRefused_WhileAChargeIsInFlight()
    {
        var past = new DateTimeOffset(2020, 1, 1, 9, 0, 0, TimeSpan.Zero);
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, past, TimeSpan.FromDays(14));
        existing.AttachPaymentMethod(BillingPaymentMethodId.New(), past);
        existing.BeginCharge("plat:conversion:pending", BillingChargePurpose.Conversion, past.AddDays(14));
        var provider = new RecordingProvider();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(new FakeSubscriptionRepository(existing), provider)
            .HandleAsync(new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), past.AddDays(20), CancellationToken.None));

        Assert.Equal("platform.subscription.charge_already_in_flight", ex.Message);
        Assert.Null(provider.CapturedContext); // no checkout was opened at the acquirer
        Assert.Equal("plat:conversion:pending", existing.PendingChargeOrderId);
    }

    // #12388 — once the operator lifts the suspension, a purchase opens a checkout again.
    [Fact]
    public async Task APurchaseAfterTheOperatorLiftedTheSuspension_OpensACheckout()
    {
        var past = new DateTimeOffset(2020, 1, 1, 9, 0, 0, TimeSpan.Zero);
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, past, TimeSpan.FromDays(14));
        existing.SuspendByOperator(past.AddDays(1));
        existing.LiftOperatorSuspension(past.AddDays(20));
        var subs = new FakeSubscriptionRepository(existing);
        var provider = new RecordingProvider();

        await Handler(subs, provider)
            .HandleAsync(new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), past.AddDays(20), CancellationToken.None);

        Assert.NotNull(provider.CapturedContext);
    }

    // #12386 — a payment would not lift the operator's suspension, so no checkout is opened; a cancellation after it changes nothing.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APurchaseAfterAnOperatorSuspension_IsRefused_BeforeAnyCheckout(bool cancelledAfterwards)
    {
        var past = new DateTimeOffset(2020, 1, 1, 9, 0, 0, TimeSpan.Zero);
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, past, TimeSpan.FromDays(14));
        existing.SuspendByOperator(past.AddDays(1));
        if (cancelledAfterwards)
            existing.Cancel(past.AddDays(2));
        var status = existing.Status;
        var subs = new FakeSubscriptionRepository(existing);
        var provider = new RecordingProvider();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(subs, provider)
            .HandleAsync(new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), past.AddDays(20), CancellationToken.None));

        Assert.Equal("platform.subscription.suspended_by_operator", ex.Message);
        Assert.Null(provider.CapturedContext);
        Assert.Equal(status, existing.Status);
        Assert.True(existing.SuspendedByOperator);
        Assert.Equal(0, subs.SaveCount);
    }

    // The scheduler priced the renewal by the monthly period; a yearly extension lands first. The renewal's money buys one month.
    [Fact]
    public async Task ARenewalGrantsThePeriodItWasPricedFor_AfterAnExtensionChangedTheRow()
    {
        var periodEnd = new DateTimeOffset(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, periodEnd.AddMonths(-2), TimeSpan.FromDays(14));
        existing.Activate(periodEnd.AddMonths(-1), periodEnd);
        existing.AttachPaymentMethod(BillingPaymentMethodId.New(), periodEnd.AddMonths(-1));
        var subs = new FakeSubscriptionRepository(existing);
        var provider = new RecordingProvider();

        await Handler(subs, provider).HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Year, null, Shown, Buyer), periodEnd.AddDays(-1), CancellationToken.None);
        var renewalOrder = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month).ToOrderId();
        existing.BeginCharge(renewalOrder, BillingChargePurpose.Renewal, periodEnd);

        await Capture(subs, provider);
        await Callback(subs, renewalOrder, BillingChargeOutcome.Success);

        Assert.Equal(periodEnd.AddMonths(13), existing.CurrentPeriodEndsAt);
        Assert.Equal(BillingPeriod.Year, existing.Period);
    }

    private static async Task Pay(FakeSubscriptionRepository subs, string orderId)
    {
        var reconcile = new ReconcileBillingWebhookHandler(
            new AcceptAllSignatureVerifier(),
            new LiqPayBillingCallbackTranslator(new BillingReconcileOptions(AllowSandboxSuccess: false)),
            new StubTokenHasher(), subs, new FakeBillingPaymentMethodRepository(), new FakeCallbackLog());
        await reconcile.ReconcileResultAsync(
            new BillingCallbackResult(orderId, "success", BillingChargeOutcome.Success, "tok_paid", "50", "Visa"),
            CancellationToken.None);
    }

    private static async Task Callback(FakeSubscriptionRepository subs, string orderId, BillingChargeOutcome outcome)
    {
        var reconcile = new ReconcileBillingWebhookHandler(
            new AcceptAllSignatureVerifier(),
            new LiqPayBillingCallbackTranslator(new BillingReconcileOptions(AllowSandboxSuccess: false)),
            new StubTokenHasher(), subs, new FakeBillingPaymentMethodRepository(), new FakeCallbackLog());
        await reconcile.ReconcileResultAsync(
            new BillingCallbackResult(orderId, outcome == BillingChargeOutcome.Success ? "success" : "failure", outcome, null, null, null),
            CancellationToken.None);
    }

    private static async Task Capture(FakeSubscriptionRepository subs, RecordingProvider provider)
    {
        var reconcile = new ReconcileBillingWebhookHandler(
            new AcceptAllSignatureVerifier(),
            new LiqPayBillingCallbackTranslator(new BillingReconcileOptions(AllowSandboxSuccess: false)),
            new StubTokenHasher(), subs, new FakeBillingPaymentMethodRepository(), new FakeCallbackLog());
        Assert.True(BillingOrderReference.TryParse(provider.CapturedContext!.OrderId, out var order));
        await reconcile.ReconcileResultAsync(
            new BillingCallbackResult(order.ToOrderId(), "success", BillingChargeOutcome.Success, "tok_ext", "50", "Visa"),
            CancellationToken.None);
    }

    private static StartSubscriptionPurchaseHandler Handler(
        FakeSubscriptionRepository subs, IBillingProvider? provider = null, IAcceptedTermsResolver? terms = null)
        => new(subs, provider ?? new RecordingProvider(), new StubReceiptEmailResolver(),
               terms ?? new StubAcceptedTermsResolver(Offer, RefundPolicy), Options);

    private static readonly AcceptedLegalDocument Offer = AcceptedLegalDocument.Create(
        AcceptedLegalDocumentKind.PublicOffer, Guid.NewGuid(), 3, new DateTimeOffset(2026, 8, 29, 0, 0, 0, TimeSpan.Zero));

    private static readonly AcceptedLegalDocument RefundPolicy = AcceptedLegalDocument.Create(
        AcceptedLegalDocumentKind.RefundPolicy, Guid.NewGuid(), 1, new DateTimeOffset(2026, 8, 3, 0, 0, 0, TimeSpan.Zero));

    // What the surface "displayed" — the editions of the two documents above. The handler refuses a
    // purchase whose disclosure no longer matches what is in force, so every ordinary test must pass the
    // matching pair; the mismatch is its own test.
    private static readonly IReadOnlyList<AcceptedTermsEdition> Shown =
    [
        new(AcceptedLegalDocumentKind.PublicOffer, 3),
        new(AcceptedLegalDocumentKind.RefundPolicy, 1),
    ];

    private sealed class StubAcceptedTermsResolver(params AcceptedLegalDocument[] documents) : IAcceptedTermsResolver
    {
        public Task<IReadOnlyList<AcceptedLegalDocument>> ResolveInForceAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<AcceptedLegalDocument>>(documents);
    }

    // #4890 — the evidence half of a purchase. The row must be able to say WHICH editions were accepted,
    // when, and under which order — and it must be the SAME order the provider is asked to charge, or the
    // record points at a payment that never happens.
    [Fact]
    public async Task Purchase_RecordsTheEditionsInForce_AgainstTheOrderItAsksTheProviderToCharge()
    {
        var subs = new FakeSubscriptionRepository();
        var provider = new RecordingProvider();
        var handler = Handler(subs, provider);

        await handler.HandleAsync(new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), Now, CancellationToken.None);

        var stored = Assert.Single(subs.Stored);
        Assert.Equal(Now, stored.TermsAcceptedAt);
        Assert.Equal(provider.CapturedContext!.OrderId, stored.TermsAcceptanceOrderId);
        Assert.Equal(
            [AcceptedLegalDocumentKind.PublicOffer, AcceptedLegalDocumentKind.RefundPolicy],
            stored.AcceptedTerms.Select(d => d.Kind));
        Assert.Equal(3, Assert.Single(stored.AcceptedTerms, d => d.Kind == AcceptedLegalDocumentKind.PublicOffer).Version);
    }

    // Selling under terms the seller cannot name is the defect #4890 closes, so an unpublished offer is a
    // refusal — and, crucially, NO row: a subscription that exists without its acceptance is exactly the
    // state the bank's request could not be answered from.
    [Fact]
    public async Task NoPublishedOffer_RefusesThePurchase_AndCreatesNothing()
    {
        var subs = new FakeSubscriptionRepository();
        var provider = new RecordingProvider();
        var handler = Handler(subs, provider, new StubAcceptedTermsResolver());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.terms_not_published", ex.Message);
        Assert.Empty(subs.Stored);
        Assert.Equal(0, subs.SaveCount);
        // The control on the assertion above: the refusal happened BEFORE the provider was asked for a
        // checkout, so no buyer was ever sent to a payment page for a contract we could not record.
        Assert.Null(provider.CapturedContext);
    }

    // The required set is the HANDLER's, not the resolver's. A resolver that returns only the offer — a
    // second implementation, or a bug in the one we have — must not be able to complete a sale under a
    // shorter list than the seller requires.
    [Fact]
    public async Task AResolverThatOmitsARequiredInstrument_CannotCompleteTheSale()
    {
        var subs = new FakeSubscriptionRepository();
        var handler = Handler(subs, null, new StubAcceptedTermsResolver(Offer));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.terms_not_published", ex.Message);
        Assert.Empty(subs.Stored);
    }

    // The load-bearing claim of #4890: what the buyer was SHOWN and what the row RECORDS cannot disagree.
    // A circuit lives for hours, so a new edition published while the checkout sat open is an ordinary
    // event — and recording ed. 4 against a page that said ed. 3 would forge the disclosure.
    [Fact]
    public async Task ACheckoutShowingASupersededEdition_IsRefused_AndRecordsNothing()
    {
        var subs = new FakeSubscriptionRepository();
        var provider = new RecordingProvider();
        var handler = Handler(subs, provider);
        IReadOnlyList<AcceptedTermsEdition> staleDisclosure =
            [new(AcceptedLegalDocumentKind.PublicOffer, 2), new(AcceptedLegalDocumentKind.RefundPolicy, 1)];

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(
                new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, staleDisclosure, Buyer), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.terms_changed", ex.Message);
        Assert.Empty(subs.Stored);
        // The control: the SAME handler and resolver accept the up-to-date disclosure, so the refusal is
        // about the edition mismatch and not about the pair being rejected for some other reason.
        await handler.HandleAsync(new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), Now, CancellationToken.None);
        Assert.Single(subs.Stored);
    }

    // Order is a rendering concern; membership and edition are not. A page that lists the refund policy
    // first must not be refused for it.
    [Fact]
    public async Task TheDisclosureIsComparedAsASet_NotAsAnOrderedList()
    {
        var subs = new FakeSubscriptionRepository();
        var handler = Handler(subs);
        IReadOnlyList<AcceptedTermsEdition> reordered =
            [new(AcceptedLegalDocumentKind.RefundPolicy, 1), new(AcceptedLegalDocumentKind.PublicOffer, 3)];

        await handler.HandleAsync(new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, reordered, Buyer), Now, CancellationToken.None);

        Assert.Single(subs.Stored);
    }

    // #11995 — a refused checkout grants nothing. The bridge trial grants Pro, so a row saved before the acquirer
    // answered left the subject a day of Pro for a sale that never started (measured on a local stand, 02.12).
    [Fact]
    public async Task ARefusedCheckout_CreatesNoRow_AndTheSubjectStaysFree()
    {
        var subs = new FakeSubscriptionRepository();
        var handler = Handler(subs, new RefusingProvider());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Month, null, Shown, Buyer), Now, CancellationToken.None));

        Assert.Empty(subs.Stored);
        Assert.Equal(0, subs.SaveCount);
        Assert.False(await new ProEntitlementQuery(subs, new FakeTimeProvider(Now)).IsProAsync(new TenantId(Subject.Id), CancellationToken.None));
    }

    // The lapsed subject's row is re-armed in memory before the acquirer is asked; a refusal must not commit it.
    [Fact]
    public async Task ARefusedCheckout_ForALapsedSubject_SavesNothing()
    {
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-40), TimeSpan.FromDays(14));
        existing.ExpireTrial(Now.AddDays(-26));
        var subs = new FakeSubscriptionRepository(existing);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler(subs, new RefusingProvider()).HandleAsync(
                new StartSubscriptionPurchaseCommand(Subject, BillingPeriod.Year, null, Shown, Buyer), Now, CancellationToken.None));

        Assert.Equal(0, subs.SaveCount);
    }

    private sealed class RefusingProvider : IBillingProvider
    {
        public Task<HostedCheckout> CreateHostedCaptureAsync(BillingChargeContext context, CancellationToken cancellationToken)
            => throw new InvalidOperationException("platform.billing.provider_not_configured");

        public BillingProviderRequest BuildTokenChargeRequest(RecurringToken token, BillingChargeContext context) => new("data", "sig");
        public BillingProviderRequest BuildStatusRequest(BillingStatusQuery query) => new("data", "sig");
        public string? ExtractAcquirerReference(string? syncResponseBody) => null;
    }

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class RecordingProvider : IBillingProvider
    {
        public BillingChargeContext? CapturedContext { get; private set; }

        public Task<HostedCheckout> CreateHostedCaptureAsync(BillingChargeContext context, CancellationToken cancellationToken)
        {
            CapturedContext = context;
            return Task.FromResult(HostedCheckout.FormPost(
                "https://acquirer.example/checkout",
                new Dictionary<string, string> { ["data"] = "data", ["signature"] = "sig" }));
        }

        public BillingProviderRequest BuildTokenChargeRequest(RecurringToken token, BillingChargeContext context) => new("data", "sig");
        public BillingProviderRequest BuildStatusRequest(BillingStatusQuery query) => new("data", "sig");
        public string? ExtractAcquirerReference(string? syncResponseBody) => null;
    }

    private sealed class StubReceiptEmailResolver : IBillingReceiptEmailResolver
    {
        public Task<string?> ResolveAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);
    }

    private sealed class FakeBillingPaymentMethodRepository : IBillingPaymentMethodRepository
    {
        public Task<IReadOnlyList<BillingPaymentMethod>> GetOfPersonAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> IsAccountDeletedAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult(DeletedAccount == person);

        public FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId? DeletedAccount { get; set; }

        public IReadOnlyList<BillingPaymentMethod> Stored => _stored;

        private readonly List<BillingPaymentMethod> _stored = [];

        public Task AddAsync(BillingPaymentMethod method, CancellationToken cancellationToken)
        {
            _stored.Add(method);
            return Task.CompletedTask;
        }

        public Task<BillingPaymentMethod?> FindByIdAsync(BillingPaymentMethodId id, CancellationToken cancellationToken)
            => Task.FromResult(_stored.FirstOrDefault(m => m.Id == id));
    }

    private sealed class AcceptAllSignatureVerifier : IBillingSignatureVerifier
    {
        public Task<bool> VerifyAsync(string data, string signature, CancellationToken cancellationToken)
            => Task.FromResult(true);
    }

    private sealed class StubTokenHasher : IBillingTokenHasher
    {
        public string Hash(string token) => "hash_" + token;
    }

    private sealed class FakeCallbackLog : IBillingCallbackLog
    {
        private readonly HashSet<(string, string)> _processed = [];

        public Task<bool> IsProcessedAsync(string orderId, string status, CancellationToken cancellationToken)
            => Task.FromResult(_processed.Contains((orderId, status)));

        public Task RecordAsync(string orderId, string status, DateTimeOffset now, CancellationToken cancellationToken)
        {
            _processed.Add((orderId, status));
            return Task.CompletedTask;
        }

        public Task<BillingCallbackRecord?> FindLatestByOrderIdAsync(string orderId, CancellationToken cancellationToken)
            => Task.FromResult<BillingCallbackRecord?>(null);
    }
}
