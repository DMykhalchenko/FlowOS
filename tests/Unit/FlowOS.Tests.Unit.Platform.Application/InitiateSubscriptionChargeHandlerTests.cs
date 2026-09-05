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

    [Fact]
    public async Task ARevokedCard_IsSkipped()
    {
        var (sub, method) = ActiveWithCard();
        method.Revoke(DateTimeOffset.UtcNow);
        var env = Env(sub, method, BillingTransportOutcome.Delivered);

        var outcome = await env.Handler.HandleAsync(new InitiateSubscriptionChargeCommand(Subject), CancellationToken.None);

        Assert.Equal(ChargeInitiationOutcome.Skipped, outcome);
        Assert.Null(sub.ChargeInitiatedAt);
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
        return new TestEnv(handler, transport);
    }

    private sealed record TestEnv(InitiateSubscriptionChargeHandler Handler, RecordingTransport Transport);

    private sealed class FakeMethodRepository(BillingPaymentMethod? method) : IBillingPaymentMethodRepository
    {
        public Task AddAsync(BillingPaymentMethod method, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<BillingPaymentMethod?> FindByIdAsync(BillingPaymentMethodId id, CancellationToken cancellationToken)
            => Task.FromResult(method is not null && method.Id == id ? method : null);
    }

    private sealed class StubProvider : IBillingProvider
    {
        public Task<HostedCheckout> CreateHostedCaptureAsync(BillingChargeContext context, CancellationToken cancellationToken)
            => Task.FromResult(HostedCheckout.Redirect("https://acquirer.example/pay"));
        public BillingProviderRequest BuildTokenChargeRequest(RecurringToken token, BillingChargeContext context) => new("data", "sig");
        public BillingProviderRequest BuildStatusRequest(string orderId) => new("data", "sig");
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

        public BillingProviderRequest BuildStatusRequest(string orderId) => new("data", "sig");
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
