using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #5041 — the reconcile core, driven by an acquirer that is NOT LiqPay. The payloads here are a made-up
// pipe-delimited format with its own status words, decoded by a stub adapter in this file; the handler
// under test is the production one, unedited. That is the whole claim of the task: adopting a second
// acquirer is an adapter, not a change to the reconcile handler.
//
// Deliberately separate from ReconcileBillingWebhookHandlerTests, which drives the SAME handler through the
// real LiqPayBillingCallbackTranslator with real LiqPay payloads. Together they are the before-and-after:
// LiqPay behaviour unchanged, and a stranger's vocabulary now reconcilable.
public sealed class ReconcileBillingWebhookProviderAgnosticTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly DateTimeOffset KnownPeriodEnd = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ARenewalSuccess_InAnotherAcquirersVocabulary_AdvancesThePeriod()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Payload(order, "SETTLED"), CancellationToken.None);

        Assert.True(sub.CurrentPeriodEndsAt > KnownPeriodEnd);
        // The dedup key is the acquirer's OWN word, not a normalized one — two providers' status
        // vocabularies never collide in the callback log.
        Assert.True(env.Callbacks.IsRecorded(order.ToOrderId(), "SETTLED"));
    }

    [Fact]
    public async Task ACaptureSuccess_SavesTheCardAgainstTheAdaptersOwnProvider()
    {
        var sub = TrialingSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Capture, Subject, BillingPeriod.Month);

        // This acquirer discloses FOUR digits, unlike LiqPay's two. The core must store what it is given:
        // the two-digit rule is LiqPay's mask format, and applying it here would render "•• 42" for a card
        // whose real tail is 4242 — a number the cardholder recognizes nowhere.
        await env.Handler.HandleAsync(Payload(order, "SETTLED", token: "tok_x", last: "4242", brand: "Mastercard"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, sub.Status);
        var method = Assert.Single(env.Methods.Saved);
        // The handler stamps the adapter's Provider rather than a hard-coded LiqPay — which is what makes
        // this branch survive a second acquirer. Only one BillingProvider value exists today, so the claim
        // being pinned is the SOURCE of the value, not a second one.
        Assert.Equal(env.Translator.Provider, method.Provider);
        Assert.Equal("4242", method.Display.Last4);
        Assert.Equal("Mastercard", method.Display.Brand);
    }

    [Fact]
    public async Task ADeclineInAnotherAcquirersVocabulary_EntersDunning()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);
        Arm(sub, order);

        await env.Handler.HandleAsync(Payload(order, "DECLINED"), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.PastDue, sub.Status);
        Assert.Equal(1, sub.DunningAttempt);
    }

    // A word this acquirer does not treat as terminal must stay non-terminal all the way through: no
    // transition AND no dedup row, so the eventual terminal notification still lands.
    [Fact]
    public async Task AWordTheAdapterCallsNonTerminal_IsNeitherAppliedNorDeduped()
    {
        var sub = ActiveSubscription();
        var env = Env(sub);
        var order = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month);

        await env.Handler.HandleAsync(Payload(order, "IN_REVIEW"), CancellationToken.None);

        Assert.Equal(KnownPeriodEnd, sub.CurrentPeriodEndsAt);
        Assert.False(env.Callbacks.IsRecorded(order.ToOrderId(), "IN_REVIEW"));
    }

    // --- helpers ---

    private static ReconcileBillingWebhookCommand Payload(
        BillingOrderReference order, string status, string? token = null, string? last = null, string? brand = null)
        => new(string.Join('|', order.ToOrderId(), status, token ?? "", last ?? "", brand ?? ""), "sig");

    // The scheduler arms the charge before it posts it, so a real result always finds its order pending.
    private static void Arm(Subscription sub, BillingOrderReference order)
    {
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), sub.StartedAt);
        sub.BeginCharge(order.ToOrderId(), order.Purpose, sub.StartedAt);
    }

    private static Subscription TrialingSubscription()
        => Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, DateTimeOffset.UtcNow, TimeSpan.FromDays(14));

    private static Subscription ActiveSubscription()
    {
        var sub = TrialingSubscription();
        sub.Activate(KnownPeriodEnd.AddDays(-30), KnownPeriodEnd);
        return sub;
    }

    private static TestEnv Env(Subscription seeded)
    {
        var subs = new FakeSubscriptionRepository(seeded);
        var methods = new StubMethodRepository();
        var callbacks = new StubCallbackLog();
        var translator = new PipeDelimitedTranslator();
        var handler = new ReconcileBillingWebhookHandler(
            new AlwaysValid(), translator, new StubHasher(), subs, methods, callbacks);
        return new TestEnv(handler, translator, methods, callbacks);
    }

    private sealed record TestEnv(
        ReconcileBillingWebhookHandler Handler,
        PipeDelimitedTranslator Translator,
        StubMethodRepository Methods,
        StubCallbackLog Callbacks);

    // A fictional acquirer: no base64, no JSON, and none of LiqPay's field names or status words.
    private sealed class PipeDelimitedTranslator : IBillingCallbackTranslator
    {
        public BillingProvider Provider => BillingProvider.LiqPay; // the only value the enum has today

        public BillingCallbackResult Translate(string payload)
        {
            var parts = payload.Split('|');
            return new BillingCallbackResult(
                OrderId: parts[0],
                StatusKey: parts[1],
                Outcome: Classify(parts[1]),
                CardToken: Nullable(parts[2]),
                CardLast: Nullable(parts[3]),
                CardBrand: Nullable(parts[4]));
        }

        public BillingCallbackResult? TranslateStatusResponse(string orderId, string body)
            => new(orderId, body, Classify(body));

        private static BillingChargeOutcome Classify(string status) => status switch
        {
            "SETTLED" => BillingChargeOutcome.Success,
            "DECLINED" => BillingChargeOutcome.Failure,
            _ => BillingChargeOutcome.Pending,
        };

        private static string? Nullable(string value) => string.IsNullOrEmpty(value) ? null : value;
    }

    private sealed class AlwaysValid : IBillingSignatureVerifier
    {
        public Task<bool> VerifyAsync(string data, string signature, CancellationToken cancellationToken)
            => Task.FromResult(true);
    }

    private sealed class StubHasher : IBillingTokenHasher
    {
        public string Hash(string token) => "hash:" + token;
    }

    private sealed class StubMethodRepository : IBillingPaymentMethodRepository
    {
        public Task<IReadOnlyList<BillingPaymentMethod>> GetOfPersonAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> IsAccountDeletedAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult(false);
        public List<BillingPaymentMethod> Saved { get; } = [];

        public Task AddAsync(BillingPaymentMethod method, CancellationToken cancellationToken)
        {
            Saved.Add(method);
            return Task.CompletedTask;
        }

        public Task<BillingPaymentMethod?> FindByIdAsync(BillingPaymentMethodId id, CancellationToken cancellationToken)
            => Task.FromResult(Saved.FirstOrDefault(m => m.Id == id));
    }

    private sealed class StubCallbackLog : IBillingCallbackLog
    {
        private readonly HashSet<(string Order, string Status)> _recorded = [];

        public bool IsRecorded(string orderId, string status) => _recorded.Contains((orderId, status));

        public Task<bool> IsProcessedAsync(string orderId, string status, CancellationToken cancellationToken)
            => Task.FromResult(_recorded.Contains((orderId, status)));

        public Task RecordAsync(string orderId, string status, DateTimeOffset processedAt, CancellationToken cancellationToken)
        {
            _recorded.Add((orderId, status));
            return Task.CompletedTask;
        }

        public Task<BillingCallbackRecord?> FindLatestByOrderIdAsync(string orderId, CancellationToken cancellationToken)
            => Task.FromResult<BillingCallbackRecord?>(null);
    }
}
