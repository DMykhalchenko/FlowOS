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

    private static BillingChargeContext Context() => new(
        Amount: Money.FromKopecks(50_000), // 500.00 UAH
        Description: "FlowOS Pro",
        OrderId: "sub:studio:abc",
        ServerCallbackUrl: "https://flowos/platform/billing/callback",
        ResultUrl: "https://flowos/admin/settings/billing");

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

    [Fact]
    public void HostedCapture_RequestsAReusableToken_NeverActionSubscribe_AndSignsWithThePlatformKey()
    {
        var request = Provider().BuildHostedCaptureRequest(Context());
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
        var request = Provider().BuildStatusRequest("plat:renewal:studio:abc:nonce");
        var payload = Decode(request.Data);

        Assert.Equal("status", payload.GetProperty("action").GetString()); // read-only — can never charge
        Assert.Equal("plat:renewal:studio:abc:nonce", payload.GetProperty("order_id").GetString());
        Assert.False(payload.TryGetProperty("amount", out _)); // no amount on a status query
        Assert.True(LiqPayBillingSignature.Verify(request.Data, request.Signature, Priv));
    }

    [Fact]
    public void StatusRequest_WithNoOrderId_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Provider().BuildStatusRequest("  "));
        Assert.Equal("platform.billing.status_order_required", ex.Message);
    }
}
