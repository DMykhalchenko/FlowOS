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

        return HostedCheckout.Redirect(created.PageUrl);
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

    // #3212's lost-callback recovery has NO Monobank path, and this refuses rather than pretending to one.
    //
    // Monobank looks an invoice up by ITS invoiceId, minted at capture time; there is no query by our own
    // merchant reference, and nothing in platform billing persists the invoiceId today (the transport keeps
    // the synchronous body for logging only). So a stuck charge on a Monobank stand cannot be settled by
    // re-query. Refusing with a typed error keeps ResolveStuckChargeHandler's contract — the charge stays
    // in flight for the next sweep — instead of a silent path that answers "inconclusive" forever without
    // ever saying why. Tracked separately; closing it means persisting the invoice id at capture.
    public BillingProviderRequest BuildStatusRequest(string orderId)
        => throw new InvalidOperationException("platform.billing.status_query_not_supported");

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
