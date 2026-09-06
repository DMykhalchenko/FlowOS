// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// The LiqPay implementation of the platform-billing provider (#3180c). Forms the signed data+signature the
// caller posts — a hosted-capture (browser) to add a card-on-file, or a server-side token charge for a
// renewal — using the platform's OWN merchant credential (PlatformBillingOptions), never a per-tenant one.
// Amounts are UAH major units, 2 decimals, as LiqPay v3 requires.
public sealed class LiqPayBillingProvider : IBillingProvider
{
    private const int Version = 3;
    private const string Currency = "UAH";

    // LiqPay's hosted checkout page. Not PlatformBillingOptions.ApiBaseUrl — that is the SERVER API root a
    // token charge is POSTed to, a different endpoint with a different contract; pointing a non-prod stand
    // at a stub server must not also move where a live buyer's browser is sent.
    private const string CheckoutUrl = "https://www.liqpay.ua/api/3/checkout";

    private readonly PlatformBillingOptions _options;

    public LiqPayBillingProvider(IOptions<PlatformBillingOptions> options) => _options = options.Value;

    // LiqPay's hosted checkout is a FIXED endpoint the browser POSTs a signed payload to — there is no call
    // to make and nothing to await, so this completes synchronously behind the async seam (#5162). The URL
    // lives here, in the acquirer's own class, because that is the only place a second acquirer's URL can
    // also live without either of them reaching the page.
    public Task<HostedCheckout> CreateHostedCaptureAsync(BillingChargeContext context, CancellationToken cancellationToken)
    {
        var request = BuildHostedCaptureRequest(context);
        return Task.FromResult(HostedCheckout.FormPost(CheckoutUrl, new Dictionary<string, string>
        {
            ["data"] = request.Data,
            ["signature"] = request.Signature,
        }));
    }

    private BillingProviderRequest BuildHostedCaptureRequest(BillingChargeContext context)
    {
        var payload = new
        {
            version = Version,
            public_key = _options.LiqPayPublicKey,
            // action:pay + recurringbytoken returns a reusable token FlowOS drives itself for each renewal.
            // NEVER action:subscribe — that hands the schedule to LiqPay and silently auto-enrolls (DEC-067).
            action = "pay",
            recurringbytoken = 1,
            amount = Amount(context),
            currency = Currency,
            description = context.Description,
            order_id = context.OrderId,
            server_url = context.ServerCallbackUrl,
            result_url = context.ResultUrl,
            rro_info = RroInfo(context),
        };

        return Sign(payload);
    }

    public BillingProviderRequest BuildTokenChargeRequest(RecurringToken token, BillingChargeContext context)
    {
        if (string.IsNullOrWhiteSpace(token.Value))
            throw new InvalidOperationException("platform.billing.method_token_required");

        var payload = new
        {
            version = Version,
            public_key = _options.LiqPayPublicKey,
            // A server-side off-session charge against the saved card token (no browser, no result_url).
            action = "paytoken",
            card_token = token.Value,
            amount = Amount(context),
            currency = Currency,
            description = context.Description,
            order_id = context.OrderId,
            server_url = context.ServerCallbackUrl,
            rro_info = RroInfo(context),
        };

        return Sign(payload);
    }

    public BillingProviderRequest BuildStatusRequest(BillingStatusQuery query)
    {
        if (string.IsNullOrWhiteSpace(query.OrderId))
            throw new InvalidOperationException("platform.billing.status_order_required");

        // action:status is a read-only query — it returns the order's authoritative result and can never
        // move money, so a lost-callback recovery re-queries rather than re-charges. LiqPay looks the order
        // up by OUR OWN order_id; AcquirerReference is Monobank's concept and is ignored here.
        var payload = new
        {
            version = Version,
            public_key = _options.LiqPayPublicKey,
            action = "status",
            order_id = query.OrderId,
        };

        return Sign(payload);
    }

    // LiqPay discloses no acquirer-own id on this path — it re-queries by OUR order_id, so there is nothing
    // for a later status query to key on beyond what BuildStatusRequest already sends.
    public string? ExtractAcquirerReference(string? syncResponseBody) => null;

    private static string Amount(BillingChargeContext context)
        => context.Amount.Uah.ToString("F2", CultureInfo.InvariantCulture);

    // #4296 — п.14 ст.9's remote-banking exemption covers what this provider charges TODAY (a service:
    // the platform subscription itself), so this is not gated behind the exemption the way Shop's goods
    // checkout is (docs/domain/shop.md — "Card checkout constraint"). It ships now because a LiqPay ПРРО
    // (SCR Каса) switch-on was measured to require rro_info to fiscalize at all — an empty/absent payload
    // produces no receipt, not a plain one — so this has to be in place before that switch, not after.
    //
    // One line per charge: a subscription has no basket, so quantity is always 1 and price == cost == the
    // charged amount. `id` reuses context.Description (already "the plan being bought", per the caller) —
    // adding a second field for the same fact would let the two drift.
    //
    // price/cost are JSON numbers, not the "F2" string the top-level checkout `amount` field uses — rro_info
    // is LiqPay's fiscalization schema, a different (and stricter) contract than the classic checkout API,
    // and a string here risks fiscalizing silently wrong rather than failing loudly (flagged in review,
    // PR #4298 — verify against a live sandbox transaction before this ships against real money).
    private static object RroInfo(BillingChargeContext context)
    {
        // Parsed back from the F2 string rather than context.Amount.Uah directly: a decimal division
        // (Kopecks / 100m) drops trailing zeros (500m, not 500.00m), and System.Text.Json preserves
        // decimal SCALE, so the parsed value keeps a stable two-decimal shape (500.00) rather than one
        // that varies with the amount (500 vs 499.99).
        var unitPrice = decimal.Parse(Amount(context), CultureInfo.InvariantCulture);
        return new
        {
            items = new[]
            {
                new { id = context.Description, amount = 1, price = unitPrice, cost = unitPrice },
            },
            // Empty, never omitted, when no receipt destination resolved (#4296 — BillingChargeContext.
            // ReceiptEmail) — the charge still fiscalizes; it just cannot be emailed to anyone yet.
            delivery_emails = context.ReceiptEmail is { Length: > 0 } email
                ? new[] { email }
                : Array.Empty<string>(),
        };
    }

    private BillingProviderRequest Sign(object payload)
    {
        var data = LiqPayBillingSignature.EncodeData(payload);
        var signature = LiqPayBillingSignature.Compute(data, _options.LiqPayPrivateKey);
        return new BillingProviderRequest(data, signature);
    }
}
