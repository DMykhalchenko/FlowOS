// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// The Monobank implementation of the platform-billing provider (#5162) — the acquirer platform billing runs
// through after the owner's 2026-09-05 ruling that LiqPay does not take platform payments.
//
// Written here rather than reused from the Payments module, which already speaks to Monobank: Platform must
// not reference a sibling module (AGENTS.md → Development Rules), and the two contexts are deliberately
// separate anyway — this one is driven by the PLATFORM'S single merchant token (studios paying FlowOS),
// Payments' by a per-tenant connection (clients paying a studio). Naming the duplication so it does not
// read as ignorance of it.
//
// Amounts are KOPECKS (Monobank's minor units), not the UAH major-unit strings LiqPay takes.
public sealed class MonobankBillingProvider : IBillingProvider
{
    // ISO 4217 numeric for UAH — Monobank takes the number, not the letter code.
    private const int UahCurrencyCode = 980;

    // How long a minted invoice page stays payable. An hour: long enough for a buyer who steps away mid
    // checkout, short enough that an abandoned invoice cannot be paid days later against a subscription
    // row whose state has moved on.
    private const int InvoiceValiditySeconds = 3600;

    private static readonly JsonSerializerOptions PayloadJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _http;
    private readonly PlatformBillingOptions _options;

    public MonobankBillingProvider(HttpClient http, IOptions<PlatformBillingOptions> options)
    {
        _http = http;
        _options = options.Value;
    }

    // Monobank has no fixed checkout address: its API MINTS one invoice page per purchase and answers with
    // that page's URL, so the capture is a real network call and the handoff is a redirect. This is the
    // acquirer that made IBillingProvider's hosted capture async (#5162) — a synchronous seam returning a
    // signed blob could not express it at all.
    public async Task<HostedCheckout> CreateHostedCaptureAsync(
        BillingChargeContext context, CancellationToken cancellationToken)
    {
        var payload = new
        {
            amount = Kopecks(context),
            ccy = UahCurrencyCode,
            merchantPaymInfo = new
            {
                reference = context.OrderId,
                destination = context.Description,
                // #4296's fiscalization line, in Monobank's vocabulary: one basket item, quantity 1,
                // priced at the whole charge, because a subscription has no basket.
                basketOrder = new[]
                {
                    new
                    {
                        name = context.Description,
                        qty = 1,
                        sum = Kopecks(context),
                        unit = "послуга",
                    },
                },
            },
            redirectUrl = context.ResultUrl,
            webHookUrl = context.ServerCallbackUrl,
            validity = InvoiceValiditySeconds,
            paymentType = "debit",
            // The card MUST be saved on this path. The plans page discloses automatic renewal BEFORE the
            // buyer clicks (spec §upgrade action, #4506), and FlowOS drives every renewal itself off the
            // stored token — an invoice minted without this would take the money and leave the promise
            // unkeepable, with nothing failing at the time.
            saveCardData = new { saveCard = true, walletId = WalletId(context) },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "api/merchant/invoice/create")
        {
            Content = JsonContent.Create(payload, options: PayloadJson),
        };
        request.Headers.Add("X-Token", MerchantToken());

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException("platform.billing.capture_not_created");

        var created = await response.Content
            .ReadFromJsonAsync<InvoiceCreateResponse>(cancellationToken)
            .ConfigureAwait(false);

        // A 2xx with no page URL is not a checkout: sending the browser nowhere would look to the buyer
        // exactly like a button that does nothing, and the Subscription row is already created by then.
        if (string.IsNullOrWhiteSpace(created?.PageUrl))
            throw new InvalidOperationException("platform.billing.capture_not_created");

        // The acquirer's own invoiceId, surfaced rather than dropped (#5192) — the raw material a status
        // re-query would need. Note it has nowhere to be PERSISTED for a Capture today: BeginCharge (the
        // only door onto PendingChargeAcquirerReference) refuses without an existing PaymentMethodId, which
        // a Capture is establishing for the FIRST time. Recovering a lost Capture webhook is a real, separate
        // gap this issue's own scope (ResolveStuckChargeCommand) does not reach — surfacing the id here is
        // what makes closing that gap later cost a wire-up, not a re-derivation.
        return HostedCheckout.Redirect(created.PageUrl, created.InvoiceId);
    }

    // The renewal charge against the saved card. Built here, POSTed by MonobankBillingHttpTransport — the
    // existing division of labour (#3180f). Data carries the JSON body rather than a base64 blob, and the
    // signature is empty: Monobank authenticates a server call by the X-Token HEADER, not by signing the
    // payload, so there is nothing to sign. The transport is the acquirer's own, so the two agree.
    public BillingProviderRequest BuildTokenChargeRequest(RecurringToken token, BillingChargeContext context)
    {
        if (string.IsNullOrWhiteSpace(token.Value))
            throw new InvalidOperationException("platform.billing.method_token_required");

        var payload = new
        {
            cardToken = token.Value,
            amount = Kopecks(context),
            ccy = UahCurrencyCode,
            redirectUrl = context.ResultUrl,
            webHookUrl = context.ServerCallbackUrl,
            initiationKind = "merchant",
            merchantPaymInfo = new
            {
                reference = context.OrderId,
                destination = context.Description,
            },
        };

        return new BillingProviderRequest(JsonSerializer.Serialize(payload, PayloadJson), string.Empty);
    }

    // #3212's lost-callback recovery, closed for Monobank by #5192: Monobank looks an invoice up by ITS OWN
    // invoiceId, never by our merchant reference, so this refuses UNLESS the caller can supply one.
    //
    // The refusal survives, narrowed to exactly the case it is still correct for: a charge armed before this
    // shipped, or on a row where the acquirer's response was never captured, has no
    // PendingChargeAcquirerReference — and for that row, re-querying would need an id nobody recorded, so
    // refusing (leaving it in flight for a human) is still the honest answer, not a regression.
    //
    // Data carries a small JSON envelope naming the invoiceId, read by MonobankBillingHttpTransport to route
    // this to the invoice-status endpoint instead of the token-charge one — the two are different Monobank
    // REST resources (GET .../invoice/status vs POST .../wallet/payment), which a single opaque
    // BillingProviderRequest cannot express as a path/verb without leaking HTTP shape into a provider-
    // agnostic contract LiqPay also implements. Signature is empty, as on every Monobank call: the header
    // authenticates, not a payload signature.
    public BillingProviderRequest BuildStatusRequest(BillingStatusQuery query)
    {
        if (string.IsNullOrWhiteSpace(query.AcquirerReference))
            throw new InvalidOperationException("platform.billing.status_query_not_supported");

        var payload = new { invoiceId = query.AcquirerReference };
        return new BillingProviderRequest(JsonSerializer.Serialize(payload, PayloadJson), string.Empty);
    }

    // Both the hosted-capture response (InvoiceCreateResponse) and a token-charge response share the same
    // "invoiceId" field name on this acquirer, so one reader covers the token-charge half of #5192's DoD —
    // the capture half is read directly off InvoiceCreateResponse above, where it already has a strongly
    // typed shape.
    public string? ExtractAcquirerReference(string? syncResponseBody)
    {
        if (string.IsNullOrWhiteSpace(syncResponseBody))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(syncResponseBody);
            return doc.RootElement.TryGetProperty("invoiceId", out var value) && value.GetString() is { Length: > 0 } id
                ? id
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Monobank's minor units ARE what Money already stores, so this reads the amount rather than converting
    // it — no rounding decision is made here, and none should be: going through the UAH major unit and back
    // would introduce one where the source of truth has none.
    private static long Kopecks(BillingChargeContext context) => context.Amount.Kopecks;

    // The wallet a saved card is filed under. Monobank groups a payer's stored cards by walletId, so it
    // must be stable per PAYER and must not be shared between payers — the subject encoded in the order id
    // is exactly that. An order id this cannot parse is refused rather than defaulted: a shared wallet
    // would offer one studio the card of another at its next renewal.
    private static string WalletId(BillingChargeContext context)
    {
        if (!BillingOrderReference.TryParse(context.OrderId, out var reference))
            throw new InvalidOperationException("platform.billing.wallet_unresolved");

        return $"{reference.Subject.Kind.ToString().ToLowerInvariant()}-{reference.Subject.Id:N}";
    }

    private string MerchantToken()
        => string.IsNullOrWhiteSpace(_options.MonobankToken)
            ? throw new InvalidOperationException("platform.billing.provider_not_configured")
            : _options.MonobankToken;

    private sealed record InvoiceCreateResponse(
        [property: JsonPropertyName("invoiceId")] string? InvoiceId,
        [property: JsonPropertyName("pageUrl")] string? PageUrl);
}
