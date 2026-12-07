using System.Net;
using System.Text;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>
/// #5162 — the outgoing half of the Monobank acquirer: the invoice it mints, and the promises that invoice
/// has to keep.
/// </summary>
/// <remarks>
/// Two of these assert something the plans page has already TOLD the buyer before they clicked (spec
/// §upgrade action, #4506): the card is saved, and the subscription renews automatically. An invoice minted
/// without <c>saveCardData</c> takes the money and leaves that promise unkeepable, with nothing failing at
/// the time — the renewal simply never happens, months later, to someone who was told it would.
/// </remarks>
public sealed class MonobankBillingProviderTests
{
    private static readonly SubscriptionSubject Studio =
        new(SubscriptionSubjectKind.Studio, Guid.Parse("0e4c5a1b-2d3f-4a5b-6c7d-8e9f0a1b2c3d"));

    [Fact]
    public async Task HostedCapture_IsARedirect_ToThePageTheAcquirerMinted()
    {
        var provider = Provider(out _);

        var checkout = await provider.CreateHostedCaptureAsync(Context(), CancellationToken.None);

        Assert.True(checkout.IsRedirect);
        Assert.Equal("https://pay.mbnk.biz/invoice-1", checkout.Url);
        Assert.Empty(checkout.FormFields);
    }

    // #5192 — the id CreateHostedCaptureAsync already parses off the response and used to drop is now
    // surfaced, not silently lost. It has nowhere on Subscription to be PERSISTED yet (Capture never arms
    // BeginCharge — see the caller-side comment), but this seam not dropping it is what makes closing that
    // gap later cost a wire-up rather than a re-derivation.
    [Fact]
    public async Task HostedCapture_SurfacesTheAcquirersInvoiceId_RatherThanDroppingIt()
    {
        var provider = Provider(out _, responseBody: """{"invoiceId":"inv-77","pageUrl":"https://pay.mbnk.biz/invoice-1"}""");

        var checkout = await provider.CreateHostedCaptureAsync(Context(), CancellationToken.None);

        Assert.Equal("inv-77", checkout.AcquirerReference);
    }

    [Fact]
    public async Task HostedCapture_SavesTheCard_BecauseThePageAlreadyPromisedAutomaticRenewal()
    {
        var provider = Provider(out var calls);

        await provider.CreateHostedCaptureAsync(Context(), CancellationToken.None);

        var saveCardData = Sent(calls).GetProperty("saveCardData");
        Assert.True(saveCardData.GetProperty("saveCard").GetBoolean());
    }

    // The wallet groups a payer's stored cards, so it must be stable per payer and shared by none. Derived
    // from the subject encoded in the order id — a shared or defaulted wallet would offer one studio the
    // card of another at its next renewal.
    [Fact]
    public async Task HostedCapture_FilesTheCardUnderAWalletDerivedFromTheSubject()
    {
        var provider = Provider(out var calls);

        await provider.CreateHostedCaptureAsync(Context(), CancellationToken.None);

        Assert.Equal(
            $"studio-{Studio.Id:N}",
            Sent(calls).GetProperty("saveCardData").GetProperty("walletId").GetString());
    }

    // An order id this cannot parse has no subject, so there is no wallet to file the card under. Refused
    // rather than defaulted, for the reason above.
    [Fact]
    public async Task HostedCapture_WithAnUnparseableOrderId_Refuses_RatherThanSharingAWallet()
    {
        var provider = Provider(out _);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => provider.CreateHostedCaptureAsync(Context(orderId: "not-an-order-reference"), CancellationToken.None));

        Assert.Equal("platform.billing.wallet_unresolved", error.Message);
    }

    // Monobank takes MINOR units and the numeric currency code, where LiqPay takes a two-decimal UAH string
    // and "UAH". Money already stores kopecks, so the amount is read rather than converted — a round trip
    // through the major unit would introduce a rounding decision where the source of truth has none.
    [Fact]
    public async Task HostedCapture_SendsKopecksAndTheNumericCurrencyCode()
    {
        var provider = Provider(out var calls);

        await provider.CreateHostedCaptureAsync(Context(), CancellationToken.None);

        var payload = Sent(calls);
        Assert.Equal(150000, payload.GetProperty("amount").GetInt64());
        Assert.Equal(980, payload.GetProperty("ccy").GetInt32());
    }

    // The reference is what comes back on the callback and the ONLY thing that correlates a payment to a
    // subscription — the acquirer's own invoice id means nothing to the reconcile core.
    [Fact]
    public async Task HostedCapture_CarriesOurOrderIdAsTheMerchantReference()
    {
        var provider = Provider(out var calls);
        var context = Context();

        await provider.CreateHostedCaptureAsync(context, CancellationToken.None);

        Assert.Equal(
            context.OrderId,
            Sent(calls).GetProperty("merchantPaymInfo").GetProperty("reference").GetString());
    }

    // A 2xx with no page URL is not a checkout. The Subscription row is already created by the time this
    // runs, so sending the browser nowhere would look to the buyer exactly like a dead button.
    [Fact]
    public async Task HostedCapture_WithNoPageUrl_Refuses_RatherThanReturningACheckoutToNowhere()
    {
        var provider = Provider(out _, responseBody: """{"invoiceId":"i-1"}""");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => provider.CreateHostedCaptureAsync(Context(), CancellationToken.None));

        Assert.Equal("platform.billing.capture_not_created", error.Message);
    }

    [Fact]
    public async Task HostedCapture_WhenTheAcquirerRefuses_Throws_RatherThanReturningAnEmptyCheckout()
    {
        var provider = Provider(out _, status: HttpStatusCode.BadRequest, responseBody: """{"errCode":"BAD_TOKEN"}""");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => provider.CreateHostedCaptureAsync(Context(), CancellationToken.None));

        Assert.Equal("platform.billing.capture_not_created", error.Message);
    }

    // #5192 — the refusal survives, narrowed to exactly the row it is still honest for: nothing was ever
    // recorded to query by. Inverted in place from the pre-#5192 test of the same intent (it used to fire
    // unconditionally): a silent "inconclusive" would leave a stuck charge unresolvable with nothing saying
    // why, so this still refuses loudly rather than guessing at an id nobody captured.
    [Fact]
    public void StatusRequest_RefusesLoudly_WhenNoAcquirerReferenceWasRecorded()
    {
        var provider = Provider(out _);

        var error = Assert.Throws<InvalidOperationException>(
            () => provider.BuildStatusRequest(new BillingStatusQuery("plat:renewal:studio:x:n", AcquirerReference: null)));

        Assert.Equal("platform.billing.status_query_not_supported", error.Message);
    }

    // The other half of the same narrowing: once an acquirer reference IS known, the refusal lifts and a
    // real query is built — by the acquirer's OWN id, never by our order_id, which means nothing to Monobank.
    [Fact]
    public void StatusRequest_QueriesByTheAcquirersOwnReference_WhenOneWasRecorded()
    {
        var provider = Provider(out _);

        var request = provider.BuildStatusRequest(new BillingStatusQuery("plat:renewal:studio:x:n", "inv-42"));
        var payload = JsonDocument.Parse(request.Data).RootElement;

        Assert.Equal("inv-42", payload.GetProperty("invoiceId").GetString());
        Assert.Equal(string.Empty, request.Signature); // the header authenticates, exactly as every other call
    }

    [Fact]
    public void ExtractAcquirerReference_ReadsTheInvoiceId_FromASyncResponseBody()
    {
        var provider = Provider(out _);

        Assert.Equal("inv-99", provider.ExtractAcquirerReference("""{"invoiceId":"inv-99","status":"success"}"""));
    }

    [Fact]
    public void ExtractAcquirerReference_IsNull_WhenTheBodyDisclosesNoInvoiceId()
    {
        var provider = Provider(out _);

        Assert.Null(provider.ExtractAcquirerReference("""{"status":"success"}"""));
        Assert.Null(provider.ExtractAcquirerReference(null));
        Assert.Null(provider.ExtractAcquirerReference("not json at all"));
    }

    // The renewal charge is authenticated by the X-Token HEADER, so there is nothing to sign — the empty
    // signature is the contract between this builder and MonobankBillingHttpTransport, not an oversight.
    [Fact]
    public void TokenCharge_CarriesTheJsonBody_AndNoSignature()
    {
        var provider = Provider(out _);

        var request = provider.BuildTokenChargeRequest(new RecurringToken("tok-abc"), Context());
        var payload = JsonDocument.Parse(request.Data).RootElement;

        Assert.Equal(string.Empty, request.Signature);
        Assert.Equal("tok-abc", payload.GetProperty("cardToken").GetString());
        Assert.Equal(150000, payload.GetProperty("amount").GetInt64());
    }

    [Fact]
    public void TokenCharge_WithNoStoredToken_Refuses()
    {
        var provider = Provider(out _);

        var error = Assert.Throws<InvalidOperationException>(
            () => provider.BuildTokenChargeRequest(new RecurringToken(string.Empty), Context()));

        Assert.Equal("platform.billing.method_token_required", error.Message);
    }

    // --- helpers ---

    private static MonobankBillingProvider Provider(
        out List<string> capturedBodies,
        HttpStatusCode status = HttpStatusCode.OK,
        string responseBody = """{"invoiceId":"i-1","pageUrl":"https://pay.mbnk.biz/invoice-1"}""")
    {
        var bodies = new List<string>();
        capturedBodies = bodies;

        var http = new HttpClient(new StubHandler(status, responseBody, bodies))
        {
            BaseAddress = new Uri("https://api.monobank.test/"),
        };

        return new MonobankBillingProvider(http, Options.Create(new PlatformBillingOptions
        {
            Provider = PlatformBillingProviders.Monobank,
            MonobankToken = "merchant-token",
            Description = "FlowOS Pro",
            ServerCallbackUrl = "https://flowos.in.ua/platform/billing/callback",
        }));
    }

    private static JsonElement Sent(List<string> bodies) => JsonDocument.Parse(Assert.Single(bodies)).RootElement;

    private static BillingChargeContext Context(string? orderId = null)
        => new(
            Amount: Money.FromUah(1500),
            Description: "FlowOS Pro",
            OrderId: orderId ?? new BillingOrderReference(BillingChargePurpose.Capture, Studio, "n1", BillingPeriod.Month).ToOrderId(),
            ServerCallbackUrl: "https://flowos.in.ua/platform/billing/callback",
            ResultUrl: "https://flowos.in.ua/admin/settings/billing");

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;
        private readonly List<string> _captured;

        public StubHandler(HttpStatusCode status, string body, List<string> captured)
        {
            _status = status;
            _body = body;
            _captured = captured;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is not null)
                _captured.Add(await request.Content.ReadAsStringAsync(cancellationToken));

            // The merchant token authenticates every server call; an implementation that forgot it would
            // fail against the real acquirer and pass every assertion below.
            Assert.Equal("merchant-token", Assert.Single(request.Headers.GetValues("X-Token")));

            return new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body, Encoding.UTF8, "application/json"),
            };
        }
    }
}
