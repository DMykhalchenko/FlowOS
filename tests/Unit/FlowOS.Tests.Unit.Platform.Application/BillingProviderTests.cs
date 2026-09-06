using System.Text;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #3180c — the LiqPay platform-billing provider forms signed requests against the platform's OWN merchant
// credential. Pure request-building (no HTTP), so fully unit-tested here.
public sealed class BillingProviderTests
{
    private const string Pub = "pub_key";
    private const string Priv = "priv_key";

    private static LiqPayBillingProvider Provider() =>
        new(Options.Create(new PlatformBillingOptions { LiqPayPublicKey = Pub, LiqPayPrivateKey = Priv }));

    private static BillingChargeContext Context(string? receiptEmail = null) => new(
        Amount: Money.FromKopecks(50_000), // 500.00 UAH
        Description: "FlowOS Pro",
        OrderId: "sub:studio:abc",
        ServerCallbackUrl: "https://flowos/platform/billing/callback",
        ResultUrl: "https://flowos/admin/settings/billing",
        ReceiptEmail: receiptEmail);

    private static JsonElement Decode(string data) =>
        JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(data))).RootElement;

    // --- signature primitive ---

    [Fact]
    public void Signature_ComputeAndVerify_RoundTrip()
    {
        var data = LiqPayBillingSignature.EncodeData(new { a = 1 });
        var sig = LiqPayBillingSignature.Compute(data, Priv);

        Assert.True(LiqPayBillingSignature.Verify(data, sig, Priv));
        Assert.False(LiqPayBillingSignature.Verify(data, sig, "other_key")); // a different key does not verify
    }

    [Fact]
    public void Signature_WithNoPrivateKey_Throws_ProviderNotConfigured()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => LiqPayBillingSignature.Compute("data", "  "));
        Assert.Equal("platform.billing.provider_not_configured", ex.Message);
    }

    // --- hosted capture (add a card-on-file) ---

    // The hosted capture is a HostedCheckout now (#5162), not a signed blob the caller knows what to do
    // with. LiqPay's is a form POST carrying (data, signature), so the payload assertions below read the
    // posted field rather than a return value — the same bytes, reached the way the browser reaches them.
    private static async Task<BillingProviderRequest> CaptureAsync(BillingChargeContext context)
    {
        var checkout = await Provider().CreateHostedCaptureAsync(context, CancellationToken.None);
        return new BillingProviderRequest(checkout.FormFields["data"], checkout.FormFields["signature"]);
    }

    // The acquirer names its OWN address, and it is the one the browser is sent to. Until #5162 this URL
    // was written in PlanComparisonPage.razor's markup, where the acquirer selection could not reach it.
    [Fact]
    public async Task HostedCapture_IsAFormPost_ToLiqPaysOwnCheckoutAddress()
    {
        var checkout = await Provider().CreateHostedCaptureAsync(Context(), CancellationToken.None);

        Assert.False(checkout.IsRedirect);
        Assert.Equal("https://www.liqpay.ua/api/3/checkout", checkout.Url);
        Assert.Equal(["data", "signature"], checkout.FormFields.Keys.OrderBy(k => k, StringComparer.Ordinal));
    }

    [Fact]
    public async Task HostedCapture_RequestsAReusableToken_NeverActionSubscribe_AndSignsWithThePlatformKey()
    {
        var request = await CaptureAsync(Context());
        var payload = Decode(request.Data);

        Assert.Equal(3, payload.GetProperty("version").GetInt32());
        Assert.Equal(Pub, payload.GetProperty("public_key").GetString());
        Assert.Equal("pay", payload.GetProperty("action").GetString());          // NEVER "subscribe" (DEC-067)
        Assert.Equal(1, payload.GetProperty("recurringbytoken").GetInt32());
        Assert.Equal("500.00", payload.GetProperty("amount").GetString());       // UAH major units, F2
        Assert.Equal("UAH", payload.GetProperty("currency").GetString());
        Assert.Equal("sub:studio:abc", payload.GetProperty("order_id").GetString());
        Assert.Equal("https://flowos/admin/settings/billing", payload.GetProperty("result_url").GetString());
        // The signature is over exactly this data, with the platform private key.
        Assert.True(LiqPayBillingSignature.Verify(request.Data, request.Signature, Priv));
    }

    // --- rro_info (#4296) — both request builders must fiscalize; LiqPay ПРРО (Каса) was measured to
    // require rro_info to produce a receipt at all, so its absence is not a degraded receipt, it is none.

    [Fact]
    public async Task HostedCapture_EmitsRroInfo_OneLine_QuantityOne_PriceAndCostEqualTheCharge()
    {
        var request = await CaptureAsync(Context(receiptEmail: "owner@studio.example"));
        var rroInfo = Decode(request.Data).GetProperty("rro_info");
        var item = rroInfo.GetProperty("items")[0];

        Assert.Equal("FlowOS Pro", item.GetProperty("id").GetString()); // the plan being bought
        Assert.Equal(1, item.GetProperty("amount").GetInt32());         // quantity, always 1 for a subscription
        // JSON numbers, not the "F2" string the top-level checkout `amount` uses — rro_info is LiqPay's
        // stricter fiscalization schema (#4296, review PR #4298).
        Assert.Equal(500.00m, item.GetProperty("price").GetDecimal());
        Assert.Equal(500.00m, item.GetProperty("cost").GetDecimal());
        Assert.Equal("owner@studio.example", rroInfo.GetProperty("delivery_emails")[0].GetString());
    }

    [Fact]
    public async Task HostedCapture_WithNoReceiptEmail_StillEmitsRroInfo_WithEmptyDeliveryEmails()
    {
        var request = await CaptureAsync(Context(receiptEmail: null));
        var rroInfo = Decode(request.Data).GetProperty("rro_info");

        // Absent rro_info produces NO receipt at all (measured) — so items must always be sent, even
        // when there is nobody yet to email it to.
        Assert.Equal(1, rroInfo.GetProperty("items").GetArrayLength());
        Assert.Equal(0, rroInfo.GetProperty("delivery_emails").GetArrayLength());
    }

    [Fact]
    public async Task HostedCapture_RroInfo_IsPartOfTheSignedData_TamperingBreaksVerification()
    {
        var request = await CaptureAsync(Context(receiptEmail: "owner@studio.example"));

        // Flip one digit inside rro_info's item cost (decode -> edit the JSON text -> re-encode, since
        // request.Data is base64 and "500.00" does not appear literally in it). If rro_info were not
        // part of the signed payload, the tampered data would still verify — it must not.
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(request.Data));
        Assert.Contains("\"cost\":500.00", json);
        var tamperedJson = json.Replace("\"cost\":500.00", "\"cost\":999.00");
        var tampered = Convert.ToBase64String(Encoding.UTF8.GetBytes(tamperedJson));

        Assert.False(LiqPayBillingSignature.Verify(tampered, request.Signature, Priv));
        Assert.True(LiqPayBillingSignature.Verify(request.Data, request.Signature, Priv)); // control: untouched still verifies
    }

    // --- server-side token charge (renewal) ---

    [Fact]
    public void TokenCharge_ChargesTheSavedToken_ServerSide_WithNoResultUrl()
    {
        var request = Provider().BuildTokenChargeRequest(new RecurringToken("tok_abc"), Context());
        var payload = Decode(request.Data);

        Assert.Equal("paytoken", payload.GetProperty("action").GetString());
        Assert.Equal("tok_abc", payload.GetProperty("card_token").GetString());
        Assert.False(payload.TryGetProperty("result_url", out _)); // no browser return on a server charge
        Assert.True(LiqPayBillingSignature.Verify(request.Data, request.Signature, Priv));
    }

    [Fact]
    public void TokenCharge_EmitsRroInfo_ARenewalNeedsAReceiptExactlyAsMuchAsTheFirstCharge()
    {
        var request = Provider().BuildTokenChargeRequest(new RecurringToken("tok_abc"), Context(receiptEmail: "owner@studio.example"));
        var rroInfo = Decode(request.Data).GetProperty("rro_info");
        var item = rroInfo.GetProperty("items")[0];

        Assert.Equal(1, item.GetProperty("amount").GetInt32());
        Assert.Equal(500.00m, item.GetProperty("price").GetDecimal());
        Assert.Equal(500.00m, item.GetProperty("cost").GetDecimal());
        Assert.Equal("owner@studio.example", rroInfo.GetProperty("delivery_emails")[0].GetString());
    }

    [Fact]
    public void TokenCharge_WithNoToken_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Provider().BuildTokenChargeRequest(new RecurringToken(""), Context()));
        Assert.Equal("platform.billing.method_token_required", ex.Message);
    }

    // --- status re-query (#3212, lost-callback recovery) ---

    [Fact]
    public void StatusRequest_IsAReadOnlyQuery_OnTheOrder_AndSigned()
    {
        var request = Provider().BuildStatusRequest(new BillingStatusQuery("plat:renewal:studio:abc:nonce", AcquirerReference: null));
        var payload = Decode(request.Data);

        Assert.Equal("status", payload.GetProperty("action").GetString()); // read-only — can never charge
        Assert.Equal("plat:renewal:studio:abc:nonce", payload.GetProperty("order_id").GetString());
        Assert.False(payload.TryGetProperty("amount", out _)); // no amount on a status query
        Assert.True(LiqPayBillingSignature.Verify(request.Data, request.Signature, Priv));
    }

    [Fact]
    public void StatusRequest_WithNoOrderId_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Provider().BuildStatusRequest(new BillingStatusQuery("  ", AcquirerReference: null)));
        Assert.Equal("platform.billing.status_order_required", ex.Message);
    }

    // LiqPay looks an order up by OUR OWN order_id (#5192) — an acquirer reference is Monobank's concept and
    // is ignored here, not merely unused; the order_id above is built with none supplied at all.
    [Fact]
    public void StatusRequest_IgnoresAnAcquirerReference_BecauseLiqPayNeedsNone()
    {
        var withReference = Provider().BuildStatusRequest(new BillingStatusQuery("plat:renewal:studio:abc:nonce", "some-acquirer-id"));
        var withoutReference = Provider().BuildStatusRequest(new BillingStatusQuery("plat:renewal:studio:abc:nonce", AcquirerReference: null));

        Assert.Equal(Decode(withoutReference.Data).GetRawText(), Decode(withReference.Data).GetRawText());
    }

    [Fact]
    public void ExtractAcquirerReference_IsAlwaysNull_BecauseLiqPayDisclosesNoSuchId()
    {
        Assert.Null(Provider().ExtractAcquirerReference("""{"status":"success","invoiceId":"not-a-liqpay-concept"}"""));
        Assert.Null(Provider().ExtractAcquirerReference(null));
    }
}
