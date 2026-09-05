using System.Collections.Concurrent;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #3216 / 3180g — recovering a charge whose webhook never arrived. Re-queries the provider status (READ-ONLY,
// never a re-charge) and feeds the terminal result through the shared reconcile core, which clears the
// in-flight marker. A transport error on the status query leaves the charge in-flight for the next sweep.
public sealed class ResolveStuckChargeHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));

    [Fact]
    public async Task StatusSuccess_ResolvesTheCharge_ViaRenew_AndClearsTheMarker()
    {
        var (sub, _) = StuckRenewal();
        var env = Env(sub, BillingTransportOutcome.Delivered, "{\"status\":\"success\"}");

        await env.Handler.HandleAsync(new ResolveStuckChargeCommand(Subject), CancellationToken.None);

        Assert.True(env.Provider.StatusRequested);           // used a status re-query, NOT a charge
        Assert.Null(sub.ChargeInitiatedAt);                  // marker cleared → resolved
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Equal(0, sub.DunningAttempt);
    }

    [Fact]
    public async Task StatusFailure_ResolvesTheCharge_ViaDunning()
    {
        var (sub, _) = StuckRenewal();
        var env = Env(sub, BillingTransportOutcome.Delivered, "{\"status\":\"failure\"}");

        await env.Handler.HandleAsync(new ResolveStuckChargeCommand(Subject), CancellationToken.None);

        Assert.Null(sub.ChargeInitiatedAt);                  // marker cleared
        Assert.Equal(SubscriptionStatus.PastDue, sub.Status);
        Assert.Equal(1, sub.DunningAttempt);
    }

    [Fact]
    public async Task AStatusQueryTransportError_LeavesTheChargeInFlight()
    {
        var (sub, _) = StuckRenewal();
        var env = Env(sub, BillingTransportOutcome.TransportError, syncBody: null);

        await env.Handler.HandleAsync(new ResolveStuckChargeCommand(Subject), CancellationToken.None);

        Assert.NotNull(sub.ChargeInitiatedAt);               // still in flight — the next sweep re-queries
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
    }

    [Fact]
    public async Task NoInFlightMarker_IsANoOp_WithoutQuerying()
    {
        // An Active subject with no in-flight charge (resolved between snapshot and now).
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, DateTimeOffset.UtcNow.AddDays(-40), TimeSpan.FromDays(14));
        sub.Activate(DateTimeOffset.UtcNow.AddDays(-31), DateTimeOffset.UtcNow.AddDays(-1));
        var env = Env(sub, BillingTransportOutcome.Delivered, "{\"status\":\"success\"}");

        await env.Handler.HandleAsync(new ResolveStuckChargeCommand(Subject), CancellationToken.None);

        Assert.False(env.Provider.StatusRequested); // nothing to resolve → no query
    }

    // --- helpers ---

    private static (Subscription Sub, string OrderId) StuckRenewal()
    {
        var method = BillingPaymentMethod.Save(
            Subject, BillingProvider.LiqPay, new RecurringToken("tok"), "hash",
            new CardDisplay("Visa", "42"), DateTimeOffset.UtcNow.AddDays(-2));
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, DateTimeOffset.UtcNow.AddDays(-40), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(method.Id, DateTimeOffset.UtcNow.AddDays(-35));
        sub.Activate(DateTimeOffset.UtcNow.AddDays(-31), DateTimeOffset.UtcNow.AddDays(-1)); // Active
        var orderId = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject).ToOrderId();
        sub.BeginCharge(orderId, BillingChargePurpose.Renewal, DateTimeOffset.UtcNow.AddHours(-1)); // in flight, stuck
        return (sub, orderId);
    }

    private static TestEnv Env(Subscription sub, BillingTransportOutcome outcome, string? syncBody)
    {
        var subs = new FakeSubscriptionRepository(sub);
        var translator = new LiqPayBillingCallbackTranslator(new BillingReconcileOptions(AllowSandboxSuccess: false));
        var reconcile = new ReconcileBillingWebhookHandler(
            new AlwaysValidVerifier(), translator, new StubHasher(), subs, new NoMethodRepository(),
            new InMemoryCallbackLog());
        var provider = new StatusRecordingProvider();
        var transport = new StubTransport(outcome, syncBody);
        var handler = new ResolveStuckChargeHandler(subs, provider, transport, translator, reconcile);
        return new TestEnv(handler, provider);
    }

    private sealed record TestEnv(ResolveStuckChargeHandler Handler, StatusRecordingProvider Provider);

    private sealed class AlwaysValidVerifier : IBillingSignatureVerifier
    {
        public Task<bool> VerifyAsync(string data, string signature, CancellationToken cancellationToken)
            => Task.FromResult(true);
    }

    private sealed class StubHasher : IBillingTokenHasher
    {
        public string Hash(string token) => "hash:" + token;
    }

    private sealed class NoMethodRepository : IBillingPaymentMethodRepository
    {
        public Task AddAsync(BillingPaymentMethod method, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<BillingPaymentMethod?> FindByIdAsync(BillingPaymentMethodId id, CancellationToken cancellationToken)
            => Task.FromResult<BillingPaymentMethod?>(null);
    }

    private sealed class InMemoryCallbackLog : IBillingCallbackLog
    {
        private readonly ConcurrentDictionary<(string, string), byte> _seen = new();
        public Task<bool> IsProcessedAsync(string orderId, string status, CancellationToken cancellationToken)
            => Task.FromResult(_seen.ContainsKey((orderId, status)));
        public Task RecordAsync(string orderId, string status, DateTimeOffset processedAt, CancellationToken cancellationToken)
        {
            _seen[(orderId, status)] = 1;
            return Task.CompletedTask;
        }
    }

    private sealed class StatusRecordingProvider : IBillingProvider
    {
        public bool StatusRequested { get; private set; }
        public Task<HostedCheckout> CreateHostedCaptureAsync(BillingChargeContext context, CancellationToken cancellationToken)
            => Task.FromResult(HostedCheckout.Redirect("https://acquirer.example/pay"));
        public BillingProviderRequest BuildTokenChargeRequest(RecurringToken token, BillingChargeContext context) => new("d", "s");
        public BillingProviderRequest BuildStatusRequest(string orderId)
        {
            StatusRequested = true;
            return new BillingProviderRequest("d", "s");
        }
    }

    private sealed class StubTransport(BillingTransportOutcome outcome, string? syncBody) : IBillingHttpTransport
    {
        public Task<BillingTransportResult> PostAsync(BillingProviderRequest request, CancellationToken cancellationToken)
            => Task.FromResult(new BillingTransportResult(outcome, syncBody));
    }
}
