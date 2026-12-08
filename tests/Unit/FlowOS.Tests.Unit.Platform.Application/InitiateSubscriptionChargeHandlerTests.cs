using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #3180f — the scheduler's per-subject charge initiation. Arms the in-flight marker and persists it BEFORE
// the outbound POST (crash-safety), picks Renewal vs Conversion from status, and treats a transport error as
// "unknown outcome, left in-flight, no dunning" — never as a charge failure. Applies NO transition itself
// (that is the webhook's job).
public sealed class InitiateSubscriptionChargeHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly SubscriptionChargeOptions Options = new("FlowOS Pro", "https://flowos/platform/billing/callback");

    [Fact]
    public async Task RenewalOnActiveWithCard_ArmsTheMarker_AndCharges()
    {
        var (sub, method) = ActiveWithCard();
        var env = Env(sub, method, BillingTransportOutcome.Delivered);

        var outcome = await env.Handler.HandleAsync(new InitiateSubscriptionChargeCommand(Subject), CancellationToken.None);

        Assert.Equal(ChargeInitiationOutcome.Delivered, outcome);
        Assert.NotNull(sub.ChargeInitiatedAt);
        Assert.True(BillingOrderReference.TryParse(sub.PendingChargeOrderId, out var order));
        Assert.Equal(BillingChargePurpose.Renewal, order.Purpose);
    }

    [Fact]
    public async Task ConversionOnTrialingWithCard_UsesTheConversionPurpose()
    {
        var (sub, method) = TrialingWithCard();
        var env = Env(sub, method, BillingTransportOutcome.Delivered);

        await env.Handler.HandleAsync(new InitiateSubscriptionChargeCommand(Subject), CancellationToken.None);

        Assert.True(BillingOrderReference.TryParse(sub.PendingChargeOrderId, out var order));
        Assert.Equal(BillingChargePurpose.Conversion, order.Purpose);
    }

    // The crash-safety seam: SaveChanges (persisting the marker) MUST happen before the POST, so a crash
    // after the charge lands reuses the same order_id.
    [Fact]
    public async Task TheMarker_IsPersisted_BeforeThePost()
    {
        var (sub, method) = ActiveWithCard();
        var env = Env(sub, method, BillingTransportOutcome.Delivered);

        await env.Handler.HandleAsync(new InitiateSubscriptionChargeCommand(Subject), CancellationToken.None);

        Assert.True(env.Transport.SaveCountAtPost >= 1);  // SaveChanges ran before the POST
        Assert.NotNull(env.Transport.MarkerAtPost);       // and the marker was set
    }

    // #5192 — the token-charge half of "persist the acquirer's own reference at capture AND at token-charge
    // time": a SECOND write, after the POST returns, onto the marker BeginCharge already armed and persisted.
    [Fact]
    public async Task DeliveredCharge_RecordsTheAcquirerReference_WhenTheProviderDisclosesOne()
    {
        var (sub, method) = ActiveWithCard();
        var subs = new FakeSubscriptionRepository(sub);
        var transport = new RecordingTransport(BillingTransportOutcome.Delivered, subs, sub);
        var handler = new InitiateSubscriptionChargeHandler(
            subs, new FakeMethodRepository(method), new AcquirerReferenceDisclosingProvider("inv-42"), transport,
            new StubReceiptEmailResolver(), Options);

        await handler.HandleAsync(new InitiateSubscriptionChargeCommand(Subject), CancellationToken.None);

        Assert.Equal("inv-42", sub.PendingChargeAcquirerReference);
    }

    // The race the WHERE-guarded write exists to close (#5192, caught in review): a webhook reconciling
    // this SAME charge on a different scope, between the POST returning and this handler's write, would
    // otherwise have its cleared marker resurrected with a now-stale reference. Simulated here by having
    // the transport itself settle the charge (Renew, which clears PendingChargeOrderId) before the handler
    // gets to record the reference — RecordingTransport already runs inside the same PostAsync call the
    // handler awaits, so this is the earliest point such a race could land.
    [Fact]
    public async Task DeliveredCharge_SkipsRecordingTheReference_IfTheChargeWasAlreadyReconciledByThen()
    {
        var (sub, method) = ActiveWithCard();
        var subs = new FakeSubscriptionRepository(sub);
        var settlesDuringPost = new SettlesDuringPostTransport(sub);
        var handler = new InitiateSubscriptionChargeHandler(
            subs, new FakeMethodRepository(method), new AcquirerReferenceDisclosingProvider("inv-42"), settlesDuringPost,
            new StubReceiptEmailResolver(), Options);

        await handler.HandleAsync(new InitiateSubscriptionChargeCommand(Subject), CancellationToken.None);

        Assert.Null(sub.PendingChargeAcquirerReference); // the guard's WHERE no longer matched — no write
        Assert.Null(sub.PendingChargeOrderId);            // the webhook's own clear is untouched either way
    }

    [Fact]
    public async Task TransportError_LeavesTheChargeInFlight_AndDoesNotDun()
    {
        var (sub, method) = ActiveWithCard();
        var env = Env(sub, method, BillingTransportOutcome.TransportError);

        var outcome = await env.Handler.HandleAsync(new InitiateSubscriptionChargeCommand(Subject), CancellationToken.None);

        Assert.Equal(ChargeInitiationOutcome.TransportError, outcome);
        Assert.NotNull(sub.ChargeInitiatedAt);                 // still in flight — the stuck sweep resolves it
        Assert.Equal(SubscriptionStatus.Active, sub.Status);   // NOT moved to PastDue/Suspended
        Assert.Equal(0, sub.DunningAttempt);                   // a transport error is never a charge failure
    }

    [Fact]
    public async Task NoPaymentMethod_IsSkipped_WithoutArming()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, DateTimeOffset.UtcNow.AddMonths(-1), TimeSpan.FromDays(14));
        sub.Activate(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(-1)); // Active, no card
        var env = Env(sub, method: null, BillingTransportOutcome.Delivered);

        var outcome = await env.Handler.HandleAsync(new InitiateSubscriptionChargeCommand(Subject), CancellationToken.None);

        Assert.Equal(ChargeInitiationOutcome.Skipped, outcome);
        Assert.Null(sub.ChargeInitiatedAt); // BeginCharge never ran
    }

    // A failed email resolution (e.g. the DB read throws) must leave the subscription untouched: the
    // sweep retries an un-armed subscription cleanly, whereas an already-armed one would be stranded
    // in-flight forever (the sweep skips it, and stuck-charge recovery queries LiqPay for an order_id
    // LiqPay was never told about, since no POST went out). Review finding, PR #4298.
    [Fact]
    public async Task AFailedReceiptEmailResolution_LeavesTheSubscriptionUnarmed()
    {
        var (sub, method) = ActiveWithCard();
        var subs = new FakeSubscriptionRepository(sub);
        var transport = new RecordingTransport(BillingTransportOutcome.Delivered, subs, sub);
        var handler = new InitiateSubscriptionChargeHandler(
            subs, new FakeMethodRepository(method), new StubProvider(), transport, new ThrowingReceiptEmailResolver(), Options);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new InitiateSubscriptionChargeCommand(Subject), CancellationToken.None));

        Assert.Null(sub.ChargeInitiatedAt); // BeginCharge never ran
        Assert.Equal(0, subs.SaveCount);    // nothing persisted
    }

    // #4531 (DEC-093) — the regression this bug fix guards: a renewal must charge the SUBJECT'S OWN period
    // price, not a flat platform-wide amount. Before the fix a six-month subscription renewed at 500 UAH
    // (the flat monthly rate) instead of the six-month price it was actually sold at. Subject here is a
    // Studio (see field above), so the six-month price is the Studio rate (8100 UAH, #4537), not the
    // Practitioner one (2700 UAH).
    [Fact]
    public async Task Renewal_ChargesTheSubscriptionsOwnPeriodPrice_NotAFlatAmount()
    {
        var method = AMethod();
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.SixMonth, DateTimeOffset.UtcNow.AddMonths(-7), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(method.Id, DateTimeOffset.UtcNow.AddMonths(-6));
        sub.Activate(DateTimeOffset.UtcNow.AddMonths(-6), DateTimeOffset.UtcNow.AddDays(-1)); // Active, NextChargeAt in the past
        var subs = new FakeSubscriptionRepository(sub);
        var provider = new RecordingProvider();
        var transport = new RecordingTransport(BillingTransportOutcome.Delivered, subs, sub);
        var handler = new InitiateSubscriptionChargeHandler(
            subs, new FakeMethodRepository(method), provider, transport, new StubReceiptEmailResolver(), Options);

        await handler.HandleAsync(new InitiateSubscriptionChargeCommand(Subject), CancellationToken.None);

        Assert.NotNull(provider.CapturedContext);
        Assert.Equal(Money.FromUah(8100m), provider.CapturedContext!.Amount);
    }

    // #4537 — a fully-comped subject must never reach the acquirer. The period advances and the marker is
    // never armed, even though the subject has a card on file.
    [Fact]
    public async Task ARenewalOnAFullyCompedSubject_NeverReachesTheAcquirer()
    {
        var (sub, method) = ActiveWithCard();
        sub.GrantDiscount(100, "related party", null, DateTimeOffset.UtcNow);
        var env = Env(sub, method, BillingTransportOutcome.Delivered);

        var outcome = await env.Handler.HandleAsync(new InitiateSubscriptionChargeCommand(Subject), CancellationToken.None);

        Assert.Equal(ChargeInitiationOutcome.Comped, outcome);
        Assert.Null(sub.ChargeInitiatedAt);
        Assert.Null(sub.PendingChargeOrderId);
        Assert.Null(env.Transport.SaveCountAtPost); // PostAsync was never called — the acquirer was never reached
    }

    // #4537 — a partial discount reduces the charged amount below the list price.
    [Fact]
    public async Task ARenewalOnAPartiallyDiscountedSubject_ChargesTheDiscountedAmount()
    {
        var (sub, method) = ActiveWithCard(); // Studio subject, list price 1500 UAH/month
        sub.GrantDiscount(50, "partner rate", null, DateTimeOffset.UtcNow);
        var subs = new FakeSubscriptionRepository(sub);
        var provider = new RecordingProvider();
        var transport = new RecordingTransport(BillingTransportOutcome.Delivered, subs, sub);
        var handler = new InitiateSubscriptionChargeHandler(
            subs, new FakeMethodRepository(method), provider, transport, new StubReceiptEmailResolver(), Options);

        await handler.HandleAsync(new InitiateSubscriptionChargeCommand(Subject), CancellationToken.None);

        Assert.Equal(Money.FromUah(750m), provider.CapturedContext!.Amount);
    }

    // #12093 / DEC-429 — a revoked card is not skipped forever: the paid period has ended, so Pro ends (Suspended, nothing charged, the
    // provider never called) and the row is no longer due, so the next sweep does not select it again.
    [Fact]
    public async Task ARevokedCard_OnARenewal_EndsTheSubscription_WithoutCalling_TheProvider()
    {
        var (sub, method) = ActiveWithCard();
        method.Revoke(method.SavedAt.AddDays(1));
        var env = Env(sub, method, BillingTransportOutcome.Delivered);

        var outcome = await env.Handler.HandleAsync(new InitiateSubscriptionChargeCommand(Subject), CancellationToken.None);

        Assert.Equal(ChargeInitiationOutcome.EndedWithoutCard, outcome);
        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.Null(sub.NextChargeAt);
        Assert.Null(sub.ChargeInitiatedAt);
        Assert.Null(env.Transport.SaveCountAtPost);
        Assert.Equal(1, env.Subs.SaveCount);
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionEndedWithoutCard);
    }

    // A carded trial whose card was revoked expires the way a trial without a card does, instead of staying Trialing and due.
    [Fact]
    public async Task ARevokedCard_OnATrialConversion_ExpiresTheTrial()
    {
        var (sub, method) = TrialingWithCard();
        method.Revoke(method.SavedAt.AddDays(1));
        var env = Env(sub, method, BillingTransportOutcome.Delivered);

        var outcome = await env.Handler.HandleAsync(new InitiateSubscriptionChargeCommand(Subject), CancellationToken.None);

        Assert.Equal(ChargeInitiationOutcome.EndedWithoutCard, outcome);
        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.Null(env.Transport.SaveCountAtPost);
        Assert.Equal(1, env.Subs.SaveCount);
        Assert.Contains(sub.DomainEvents, e => e is SubscriptionTrialExpired);
    }

    // --- helpers ---

    private static (Subscription Sub, BillingPaymentMethod Method) ActiveWithCard()
    {
        var method = AMethod();
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, DateTimeOffset.UtcNow.AddMonths(-1), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(method.Id, DateTimeOffset.UtcNow.AddDays(-2));
        sub.Activate(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(-1)); // Active, NextChargeAt in the past
        return (sub, method);
    }

    private static (Subscription Sub, BillingPaymentMethod Method) TrialingWithCard()
    {
        var method = AMethod();
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, DateTimeOffset.UtcNow.AddDays(-15), TimeSpan.FromDays(14)); // trial ended
        sub.AttachPaymentMethod(method.Id, DateTimeOffset.UtcNow.AddDays(-1)); // still Trialing, now carded
        return (sub, method);
    }

    private static BillingPaymentMethod AMethod()
        => BillingPaymentMethod.Save(
            Subject, BillingProvider.LiqPay, new RecurringToken("tok_1"), "hash_1",
            new CardDisplay("Visa", "42"), DateTimeOffset.UtcNow.AddDays(-2));

    private static TestEnv Env(Subscription sub, BillingPaymentMethod? method, BillingTransportOutcome outcome)
    {
        var subs = new FakeSubscriptionRepository(sub);
        var transport = new RecordingTransport(outcome, subs, sub);
        var handler = new InitiateSubscriptionChargeHandler(
            subs, new FakeMethodRepository(method), new StubProvider(), transport, new StubReceiptEmailResolver(), Options);
        return new TestEnv(handler, transport, subs);
    }

    private sealed record TestEnv(InitiateSubscriptionChargeHandler Handler, RecordingTransport Transport, FakeSubscriptionRepository Subs);

    private sealed class FakeMethodRepository(BillingPaymentMethod? method) : IBillingPaymentMethodRepository
    {
        public Task<IReadOnlyList<BillingPaymentMethod>> GetOfPersonAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> IsAccountDeletedAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task AddAsync(BillingPaymentMethod method, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<BillingPaymentMethod?> FindByIdAsync(BillingPaymentMethodId id, CancellationToken cancellationToken)
            => Task.FromResult(method is not null && method.Id == id ? method : null);
    }

    private sealed class StubProvider : IBillingProvider
    {
        public Task<HostedCheckout> CreateHostedCaptureAsync(BillingChargeContext context, CancellationToken cancellationToken)
            => Task.FromResult(HostedCheckout.Redirect("https://acquirer.example/pay"));
        public BillingProviderRequest BuildTokenChargeRequest(RecurringToken token, BillingChargeContext context) => new("data", "sig");
        public BillingProviderRequest BuildStatusRequest(BillingStatusQuery query) => new("data", "sig");
        public string? ExtractAcquirerReference(string? syncResponseBody) => null;
    }

    // Captures the charge context a renewal builds — RecordingProvider (not StubProvider) is what lets a
    // test assert the AMOUNT the token-charge request was actually built with.
    private sealed class RecordingProvider : IBillingProvider
    {
        public BillingChargeContext? CapturedContext { get; private set; }

        public Task<HostedCheckout> CreateHostedCaptureAsync(BillingChargeContext context, CancellationToken cancellationToken)
            => Task.FromResult(HostedCheckout.Redirect("https://acquirer.example/pay"));

        public BillingProviderRequest BuildTokenChargeRequest(RecurringToken token, BillingChargeContext context)
        {
            CapturedContext = context;
            return new BillingProviderRequest("data", "sig");
        }

        public BillingProviderRequest BuildStatusRequest(BillingStatusQuery query) => new("data", "sig");
        public string? ExtractAcquirerReference(string? syncResponseBody) => null;
    }

    // Stands in for Monobank's ExtractAcquirerReference always finding an invoiceId — isolates the handler's
    // OWN persist-after-POST behaviour from the real parsing logic, which MonobankBillingProviderTests covers.
    private sealed class AcquirerReferenceDisclosingProvider(string reference) : IBillingProvider
    {
        public Task<HostedCheckout> CreateHostedCaptureAsync(BillingChargeContext context, CancellationToken cancellationToken)
            => Task.FromResult(HostedCheckout.Redirect("https://acquirer.example/pay"));
        public BillingProviderRequest BuildTokenChargeRequest(RecurringToken token, BillingChargeContext context) => new("data", "sig");
        public BillingProviderRequest BuildStatusRequest(BillingStatusQuery query) => new("data", "sig");
        public string? ExtractAcquirerReference(string? syncResponseBody) => reference;
    }

    // Reconciles the SAME charge (Renew, clearing PendingChargeOrderId) from inside PostAsync, standing in
    // for a webhook landing on a different DbContext scope between the outbound POST returning and the
    // handler's own follow-up write — the earliest point that race could actually occur.
    private sealed class SettlesDuringPostTransport(Subscription sub) : IBillingHttpTransport
    {
        public Task<BillingTransportResult> PostAsync(BillingProviderRequest request, CancellationToken cancellationToken)
        {
            sub.Renew(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30), DateTimeOffset.UtcNow.AddDays(30));
            return Task.FromResult(new BillingTransportResult(BillingTransportOutcome.Delivered, "{}"));
        }
    }

    private sealed class StubReceiptEmailResolver : IBillingReceiptEmailResolver
    {
        public Task<string?> ResolveAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);
    }

    private sealed class ThrowingReceiptEmailResolver : IBillingReceiptEmailResolver
    {
        public Task<string?> ResolveAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
            => throw new InvalidOperationException("db unavailable");
    }

    // Captures the state at POST time so the test can prove the marker was persisted BEFORE the outbound call.
    private sealed class RecordingTransport(BillingTransportOutcome outcome, FakeSubscriptionRepository subs, Subscription sub)
        : IBillingHttpTransport
    {
        public int? SaveCountAtPost { get; private set; }
        public DateTimeOffset? MarkerAtPost { get; private set; }

        public Task<BillingTransportResult> PostAsync(BillingProviderRequest request, CancellationToken cancellationToken)
        {
            SaveCountAtPost = subs.SaveCount;
            MarkerAtPost = sub.ChargeInitiatedAt;
            return Task.FromResult(new BillingTransportResult(outcome, "{}"));
        }
    }
}
