using System.Collections.Concurrent;
using System.Net;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using Microsoft.Extensions.Options;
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

    // #5192 — the case ResolveStuckChargeHandler could never settle before: a lost Monobank callback. Wires
    // the REAL Monobank provider/transport/translator (not the LiqPay stand-ins the tests above use) so the
    // GET-vs-POST routing and the invoice-status shape are exercised end to end, not just the query building.
    [Fact]
    public async Task MonobankLostCallback_IsSettled_BySweep_WhenAnAcquirerReferenceWasRecorded()
    {
        var sub = StuckMonobankRenewal(acquirerReference: "inv-42");
        var env = MonobankEnv(sub, HttpStatusCode.OK, """{"status":"success","reference":"ignored-not-ours"}""");

        await env.Handler.HandleAsync(new ResolveStuckChargeCommand(Subject), CancellationToken.None);

        Assert.Equal("inv-42", Assert.Single(env.RequestedInvoiceIds)); // queried BY the acquirer's own reference
        Assert.Null(sub.ChargeInitiatedAt);               // marker cleared → resolved
        Assert.Null(sub.PendingChargeAcquirerReference);  // cleared with the rest of the marker
        Assert.Equal(SubscriptionStatus.Active, sub.Status);
    }

    // The refusal this issue narrowed, not removed (ADR-0020): a charge armed before #5192 shipped has no
    // acquirer reference to query by, and re-querying with none would be guessing at an id nobody recorded.
    [Fact]
    public async Task MonobankLostCallback_WithNoAcquirerReferenceRecorded_StillRefusesLoudly()
    {
        var sub = StuckMonobankRenewal(acquirerReference: null);
        var env = MonobankEnv(sub, HttpStatusCode.OK, """{"status":"success"}""");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => env.Handler.HandleAsync(new ResolveStuckChargeCommand(Subject), CancellationToken.None));

        Assert.Equal("platform.billing.status_query_not_supported", error.Message);
        Assert.NotNull(sub.ChargeInitiatedAt); // untouched — still in flight, exactly as before this issue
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
        var orderId = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month).ToOrderId();
        sub.BeginCharge(orderId, BillingChargePurpose.Renewal, DateTimeOffset.UtcNow.AddHours(-1)); // in flight, stuck
        return (sub, orderId);
    }

    private static Subscription StuckMonobankRenewal(string? acquirerReference)
    {
        var method = BillingPaymentMethod.Save(
            Subject, BillingProvider.Monobank, new RecurringToken("tok"), "hash",
            new CardDisplay("Visa", "4242"), DateTimeOffset.UtcNow.AddDays(-2));
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, DateTimeOffset.UtcNow.AddDays(-40), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(method.Id, DateTimeOffset.UtcNow.AddDays(-35));
        sub.Activate(DateTimeOffset.UtcNow.AddDays(-31), DateTimeOffset.UtcNow.AddDays(-1)); // Active
        var orderId = BillingOrderReference.New(BillingChargePurpose.Renewal, Subject, BillingPeriod.Month).ToOrderId();
        sub.BeginCharge(orderId, BillingChargePurpose.Renewal, DateTimeOffset.UtcNow.AddHours(-1)); // in flight, stuck
        if (acquirerReference is not null)
            sub.RecordAcquirerReference(acquirerReference);
        return sub;
    }

    // RequestedInvoiceIds is the SAME list the stub handler appends to — read it AFTER HandleAsync runs, not
    // at env-construction time, since the request this test cares about has not happened yet at that point.
    private sealed record MonobankTestEnv(ResolveStuckChargeHandler Handler, List<string> RequestedInvoiceIds);

    private static MonobankTestEnv MonobankEnv(Subscription sub, HttpStatusCode status, string responseBody)
    {
        var subs = new FakeSubscriptionRepository(sub);
        var translator = new MonobankBillingCallbackTranslator();
        var reconcile = new ReconcileBillingWebhookHandler(
            new AlwaysValidVerifier(), translator, new StubHasher(), subs, new NoMethodRepository(),
            new InMemoryCallbackLog());

        var options = Options.Create(new PlatformBillingOptions
        {
            Provider = PlatformBillingProviders.Monobank,
            MonobankToken = "merchant-token",
            Description = "FlowOS Pro",
            ServerCallbackUrl = "https://flowos.in.ua/platform/billing/callback",
        });
        var recordedInvoiceIds = new List<string>();
        var http = new HttpClient(new InvoiceStatusStubHandler(status, responseBody, recordedInvoiceIds))
        {
            BaseAddress = new Uri("https://api.monobank.test/"),
        };
        var provider = new MonobankBillingProvider(http, options);
        var transport = new MonobankBillingHttpTransport(http, options);
        var handler = new ResolveStuckChargeHandler(subs, provider, transport, translator, reconcile);
        return new MonobankTestEnv(handler, recordedInvoiceIds);
    }

    // Answers ONLY GET api/merchant/invoice/status?invoiceId=... — a request to any other path/verb means
    // the transport routed a status query the same way it routes a token charge, which this test exists to
    // catch (the two go to genuinely different Monobank endpoints).
    private sealed class InvoiceStatusStubHandler(HttpStatusCode status, string body, List<string> recordedInvoiceIds) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.StartsWith("api/merchant/invoice/status", request.RequestUri!.PathAndQuery.TrimStart('/'));
            Assert.Equal("merchant-token", Assert.Single(request.Headers.GetValues("X-Token")));

            var invoiceId = request.RequestUri.Query.TrimStart('?')
                .Split('&')
                .Select(p => p.Split('='))
                .FirstOrDefault(kv => kv[0] == "invoiceId")?
                .ElementAtOrDefault(1);
            recordedInvoiceIds.Add(invoiceId is null ? string.Empty : Uri.UnescapeDataString(invoiceId));

            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
        }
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
        public Task<IReadOnlyList<BillingPaymentMethod>> GetOfPersonAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> IsAccountDeletedAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult(false);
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

        public Task<BillingCallbackRecord?> FindLatestByOrderIdAsync(string orderId, CancellationToken cancellationToken)
            => Task.FromResult<BillingCallbackRecord?>(null);
    }

    private sealed class StatusRecordingProvider : IBillingProvider
    {
        public bool StatusRequested { get; private set; }
        public Task<HostedCheckout> CreateHostedCaptureAsync(BillingChargeContext context, CancellationToken cancellationToken)
            => Task.FromResult(HostedCheckout.Redirect("https://acquirer.example/pay"));
        public BillingProviderRequest BuildTokenChargeRequest(RecurringToken token, BillingChargeContext context) => new("d", "s");
        public BillingProviderRequest BuildStatusRequest(BillingStatusQuery query)
        {
            StatusRequested = true;
            return new BillingProviderRequest("d", "s");
        }
        public string? ExtractAcquirerReference(string? syncResponseBody) => null;
    }

    private sealed class StubTransport(BillingTransportOutcome outcome, string? syncBody) : IBillingHttpTransport
    {
        public Task<BillingTransportResult> PostAsync(BillingProviderRequest request, CancellationToken cancellationToken)
            => Task.FromResult(new BillingTransportResult(outcome, syncBody));
    }
}
