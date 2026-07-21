using System.Text;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #3180d — the authoritative async result path. Reconciles a signed LiqPay callback into the correct
// Subscription / BillingPaymentMethod transition, rejects a forgery before any mutation, and is idempotent
// under replay. Driven through the real Subscription aggregate (no mocking of domain logic) with hand-fakes
// for the infrastructure ports.
public sealed class ReconcileBillingWebhookHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));

    // --- signature is the gate ---

    [Fact]
    public async Task InvalidSignature_Throws_AndAppliesNoTransition()
    {
        var sub = ActiveSubscription();
        var env = Env(sub, signatureValid: false);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None));

        Assert.Equal("platform.billing.invalid_signature", ex.Message);
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Null(sub.NextChargeAt);            // Renew never ran
        Assert.Empty(env.Callbacks.Recorded);     // nothing deduped
    }

    [Fact]
    public async Task UnrecognizedOrder_Throws()
    {
        var env = Env(ActiveSubscription());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            env.Handler.HandleAsync(new ReconcileBillingWebhookCommand(EncodeData("garbage-order", "success"), "sig"), CancellationToken.None));

        Assert.Equal("platform.billing.order_unrecognized", ex.Message);
    }

    // --- capture (add card + convert) ---

    [Fact]
    public async Task CaptureSuccess_SavesTheCard_Attaches_AndConvertsTheTrial()
    {
        var sub = TrialingSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Capture, Subject);

        // LiqPay's sender_card_mask2 discloses only the last TWO digits: "473118*50".
        await env.Handler.HandleAsync(
            Command(order, "success", token: "card_tok_1", mask: "473118*50", brand: "Visa"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);          // trial converted
        Assert.NotNull(sub.PaymentMethodId);
        var method = Assert.Single(env.Methods.Saved);
        Assert.Equal(method.Id, sub.PaymentMethodId);
        Assert.Equal("50", method.Display.Last4);
        Assert.Equal("Visa", method.Display.Brand);
        Assert.Equal(BillingProvider.LiqPay, method.Provider);
        Assert.True(env.Callbacks.IsRecorded(order.ToOrderId(), "success"));
    }

    [Fact]
    public async Task CaptureFailure_LeavesTheTrialUntouched_ButDedups()
    {
        var sub = TrialingSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Capture, Subject);

        await env.Handler.HandleAsync(Command(order, "failure"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);   // trial can still be retried
        Assert.Null(sub.PaymentMethodId);
        Assert.Empty(env.Methods.Saved);
        Assert.True(env.Callbacks.IsRecorded(order.ToOrderId(), "failure")); // retries of this failure no-op
    }

    // --- renewal (recurring charge) ---

    [Fact]
    public async Task RenewalSuccess_AdvancesThePeriod_AndArmsTheNextCharge()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject);

        await env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.NotNull(sub.NextChargeAt);     // Renew sets it; Activate did not
        Assert.Equal(0, sub.DunningAttempt);
    }

    [Fact]
    public async Task RenewalFailure_EntersDunning()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject);

        await env.Handler.HandleAsync(Command(order, "failure"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.PastDue, sub.Status);
        Assert.Equal(1, sub.DunningAttempt);
    }

    // --- idempotency ---

    [Fact]
    public async Task ReplayedCallback_IsNoOp()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject);
        env.Callbacks.Seed(order.ToOrderId(), "success"); // already processed once

        await env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Null(sub.NextChargeAt);   // Renew was skipped — no second transition
        Assert.Equal(0, sub.DunningAttempt);
    }

    [Fact]
    public async Task NonTerminalStatus_IsIgnored_AndNotDeduped()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject);

        await env.Handler.HandleAsync(Command(order, "processing"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        Assert.Null(sub.NextChargeAt);
        // Not deduped — the eventual terminal callback (a different status) must still land.
        Assert.False(env.Callbacks.IsRecorded(order.ToOrderId(), "processing"));
    }

    // --- out-of-state callbacks are acknowledged, never looped (a throw here would 500 → infinite retry) ---

    [Fact]
    public async Task CaptureSuccess_OnCancelledSubscription_IsAcknowledged_WithoutTransition()
    {
        var sub = CancelledSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Capture, Subject);

        await env.Handler.HandleAsync(Command(order, "success", token: "card_tok_1"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Cancelled, sub.Status);   // AttachPaymentMethod would throw — guarded
        Assert.Null(sub.PaymentMethodId);
        Assert.Empty(env.Methods.Saved);
        Assert.True(env.Callbacks.IsRecorded(order.ToOrderId(), "success")); // deduped so retries stop
    }

    [Fact]
    public async Task RenewalSuccess_OnATrialingSubscription_IsAcknowledged_WithoutTransition()
    {
        var sub = TrialingSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject);

        await env.Handler.HandleAsync(Command(order, "success"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);   // Renew would throw — guarded
        Assert.Null(sub.NextChargeAt);
        Assert.True(env.Callbacks.IsRecorded(order.ToOrderId(), "success"));
    }

    // --- helpers ---

    private static Subscription TrialingSubscription()
        => Subscription.StartTrial(Subject, SubscriptionPlan.Pro, DateTimeOffset.UtcNow, TimeSpan.FromDays(14));

    private static Subscription ActiveSubscription()
    {
        var sub = TrialingSubscription();
        sub.Activate(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMonths(1));
        return sub;
    }

    private static Subscription CancelledSubscription()
    {
        var sub = TrialingSubscription();
        sub.Cancel(DateTimeOffset.UtcNow);
        return sub;
    }

    private static ReconcileBillingWebhookCommand Command(
        BillingOrderReference order, string status, string? token = null, string? mask = null, string? brand = null)
        => new(EncodeData(order.ToOrderId(), status, token, mask, brand), "sig");

    private static string EncodeData(string orderId, string status, string? token = null, string? mask = null, string? brand = null)
    {
        var obj = new Dictionary<string, object?> { ["order_id"] = orderId, ["status"] = status };
        if (token is not null) obj["token"] = token;
        if (mask is not null) obj["sender_card_mask2"] = mask;
        if (brand is not null) obj["sender_card_type"] = brand;
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(obj)));
    }

    private static TestEnv Env(Subscription seeded, bool signatureValid = true)
    {
        var subs = new FakeSubscriptionRepository(seeded);
        var methods = new FakeBillingPaymentMethodRepository();
        var callbacks = new FakeBillingCallbackLog();
        var handler = new ReconcileBillingWebhookHandler(
            new StubSignatureVerifier(signatureValid), new StubTokenHasher(), subs, methods, callbacks);
        return new TestEnv(handler, subs, methods, callbacks);
    }

    private sealed record TestEnv(
        ReconcileBillingWebhookHandler Handler,
        FakeSubscriptionRepository Subs,
        FakeBillingPaymentMethodRepository Methods,
        FakeBillingCallbackLog Callbacks);

    private sealed class StubSignatureVerifier(bool valid) : IBillingSignatureVerifier
    {
        public bool Verify(string data, string signature) => valid;
    }

    private sealed class StubTokenHasher : IBillingTokenHasher
    {
        public string Hash(string token) => "hash:" + token;
    }

    private sealed class FakeSubscriptionRepository(Subscription subscription) : ISubscriptionRepository
    {
        public int SaveCount { get; private set; }

        public Task<Subscription?> FindBySubjectAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
            => Task.FromResult<Subscription?>(subscription.Subject == subject ? subscription : null);

        public Task AddAsync(Subscription subscription, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeBillingPaymentMethodRepository : IBillingPaymentMethodRepository
    {
        public List<BillingPaymentMethod> Saved { get; } = [];

        public Task AddAsync(BillingPaymentMethod method, CancellationToken cancellationToken)
        {
            Saved.Add(method);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeBillingCallbackLog : IBillingCallbackLog
    {
        public HashSet<(string Order, string Status)> Recorded { get; } = [];

        public void Seed(string orderId, string status) => Recorded.Add((orderId, status));

        public bool IsRecorded(string orderId, string status) => Recorded.Contains((orderId, status));

        public Task<bool> IsProcessedAsync(string orderId, string status, CancellationToken cancellationToken)
            => Task.FromResult(Recorded.Contains((orderId, status)));

        public Task RecordAsync(string orderId, string status, DateTimeOffset processedAt, CancellationToken cancellationToken)
        {
            Recorded.Add((orderId, status));
            return Task.CompletedTask;
        }
    }
}
