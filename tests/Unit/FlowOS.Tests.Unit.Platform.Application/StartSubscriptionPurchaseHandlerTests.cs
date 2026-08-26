using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #4477 — the Старт/Бізнес purchase path. Creates the subject's Subscription row and returns the signed
// hosted-capture request; no domain transition of its own (reuses StartTrial). The Capture-success
// composition with ReconcileBillingWebhookHandler is proved separately below, exercising the DEC-088
// Starter-gate (#4337) end-to-end per this task's own DoD item.
public sealed class StartSubscriptionPurchaseHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly DateTimeOffset Now = new(2026, 8, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly SubscriptionChargeOptions Options =
        new(Money.FromUah(2500m), "FlowOS Pro", "https://flowos/platform/billing/callback");

    [Fact]
    public async Task Starter_CreatesATrialingSubscription_AtTheChosenPlan()
    {
        var subs = new FakeSubscriptionRepository();
        var handler = Handler(subs);

        await handler.HandleAsync(new StartSubscriptionPurchaseCommand(Subject, SubscriptionPlan.Starter, null), Now, CancellationToken.None);

        var stored = Assert.Single(subs.Stored);
        Assert.Equal(SubscriptionPlan.Starter, stored.Plan);
        Assert.Equal(SubscriptionStatus.Trialing, stored.Status);
        Assert.Equal(1, subs.SaveCount);
    }

    [Fact]
    public async Task Business_ReturnsAHostedCaptureRequest_PricedAtTheBusinessAmount()
    {
        var subs = new FakeSubscriptionRepository();
        var provider = new RecordingProvider();
        var handler = Handler(subs, provider);

        var request = await handler.HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, SubscriptionPlan.Business, "https://flowos/return"), Now, CancellationToken.None);

        Assert.Equal("data", request.Data);
        Assert.Equal("sig", request.Signature);
        Assert.NotNull(provider.CapturedContext);
        Assert.Equal(Money.FromUah(5000m), provider.CapturedContext!.Amount);
        Assert.Equal("https://flowos/return", provider.CapturedContext.ResultUrl);
        Assert.True(BillingOrderReference.TryParse(provider.CapturedContext.OrderId, out var order));
        Assert.Equal(BillingChargePurpose.Capture, order.Purpose);
        Assert.Equal(Subject, order.Subject);
    }

    // Розвиток/Pro purchase is out of scope (#3185's grandfather trial already covers existing Pro
    // subjects) — refused, not silently accepted at some default plan.
    [Fact]
    public async Task Pro_IsRefused_NotSilentlyAccepted()
    {
        var handler = Handler(new FakeSubscriptionRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new StartSubscriptionPurchaseCommand(Subject, SubscriptionPlan.Pro, null), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.plan_not_purchasable", ex.Message);
    }

    [Fact]
    public async Task ASubjectWithAnExistingSubscription_IsRefused()
    {
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, Now.AddDays(-30), TimeSpan.FromDays(14));
        var subs = new FakeSubscriptionRepository(existing);
        var handler = Handler(subs);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new StartSubscriptionPurchaseCommand(Subject, SubscriptionPlan.Starter, null), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.already_exists", ex.Message);
        Assert.Single(subs.Stored); // nothing new was added
    }

    // The DoD's own end-to-end requirement: purchasing Starter, then the hosted-capture callback
    // succeeding, must compose with ProEntitlementQuery (what PaymentProviderConnectionsClient.IsProAsync
    // reads, #4337) flipping true — proving the purchase path and the Starter-gate agree on one state.
    [Fact]
    public async Task PurchaseThenSuccessfulCapture_UnlocksIsProAsync_ForTheSameSubject()
    {
        var subs = new FakeSubscriptionRepository();
        var methods = new FakeBillingPaymentMethodRepository();
        var provider = new RecordingProvider();
        var purchase = Handler(subs, provider);

        var request = await purchase.HandleAsync(
            new StartSubscriptionPurchaseCommand(Subject, SubscriptionPlan.Starter, null), Now, CancellationToken.None);

        // The bridge trial already grants entitlement on its own (Subscription.GrantsPro, unchanged by
        // this task) — so the composition this proves is what the trial CANNOT: a payment method attached
        // and the subscription moved to Active, both driven by the SAME capture success this purchase
        // requested. Before the capture, neither has happened yet.
        var stored = Assert.Single(subs.Stored);
        Assert.Equal(SubscriptionStatus.Trialing, stored.Status);
        Assert.Null(stored.PaymentMethodId);

        var entitlements = new ProEntitlementQuery(subs);
        Assert.True(await entitlements.IsProAsync(new TenantId(Subject.Id), CancellationToken.None)); // via the trial, not yet a card

        var reconcile = new ReconcileBillingWebhookHandler(
            new AcceptAllSignatureVerifier(), new StubTokenHasher(), subs, methods,
            new FakeCallbackLog(), new BillingReconcileOptions(AllowSandboxSuccess: false));

        Assert.True(BillingOrderReference.TryParse(provider.CapturedContext!.OrderId, out var order));
        await reconcile.ReconcileResultAsync(order.ToOrderId(), "success", "tok_new", "473118*50", "Visa", CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, stored.Status);
        Assert.NotNull(stored.PaymentMethodId);
        Assert.True(await entitlements.IsProAsync(new TenantId(Subject.Id), CancellationToken.None));
    }

    private static StartSubscriptionPurchaseHandler Handler(FakeSubscriptionRepository subs, IBillingProvider? provider = null)
        => new(subs, provider ?? new RecordingProvider(), new StubReceiptEmailResolver(), Options);

    private sealed class RecordingProvider : IBillingProvider
    {
        public BillingChargeContext? CapturedContext { get; private set; }

        public BillingProviderRequest BuildHostedCaptureRequest(BillingChargeContext context)
        {
            CapturedContext = context;
            return new BillingProviderRequest("data", "sig");
        }

        public BillingProviderRequest BuildTokenChargeRequest(RecurringToken token, BillingChargeContext context) => new("data", "sig");
        public BillingProviderRequest BuildStatusRequest(string orderId) => new("data", "sig");
    }

    private sealed class StubReceiptEmailResolver : IBillingReceiptEmailResolver
    {
        public Task<string?> ResolveAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);
    }

    private sealed class FakeBillingPaymentMethodRepository : IBillingPaymentMethodRepository
    {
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
        public bool Verify(string data, string signature) => true;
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
    }
}
