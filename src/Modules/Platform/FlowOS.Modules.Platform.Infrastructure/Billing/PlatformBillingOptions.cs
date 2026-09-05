// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// The platform's OWN single LiqPay merchant credential (#3180c) — the account studios and practitioners
// pay their FlowOS subscription INTO. Bound from config/SOPS, NOT a per-tenant PaymentProviderConnection
// (that is the client→studio Payments context, kept separate). Empty keys are tolerated at bind time so
// the app boots unconfigured; signing throws a typed error only when a charge is actually attempted.
public sealed class PlatformBillingOptions
{
    public const string SectionName = "PlatformBilling";

    // #5031 — which acquirer this stand bills through. Empty means the default, LiqPay; a name that is not
    // registered refuses to boot rather than falling back (PlatformBillingProviderServiceCollectionExtensions).
    // The single acquirer was a single point of failure for all platform revenue: on 2026-09-03 the LiqPay
    // merchant was refused activation, and an approved second one could not have restored billing, because
    // the code knew exactly one provider.
    public string Provider { get; set; } = string.Empty;

    public string LiqPayPublicKey { get; set; } = string.Empty;
    public string LiqPayPrivateKey { get; set; } = string.Empty;

    // #5162 — the platform's Monobank ACQUIRING token (X-Token). One secret, not a pair: Monobank
    // authenticates a server call by this header and signs its callbacks with its OWN key, which is fetched
    // rather than configured (MonobankBillingPublicKeyCache). Empty is tolerated at bind time like the
    // LiqPay pair above — a stand boots unconfigured and refuses only when a charge is actually attempted.
    public string MonobankToken { get; set; } = string.Empty;

    // The Monobank API root. Its own value rather than ApiBaseUrl, because the two acquirers can be
    // configured on one stand — the selection decides which is USED, and a shared field would make a
    // switch between them silently point one at the other's host.
    public string MonobankApiBaseUrl { get; set; } = "https://api.monobank.ua/";

    // #3180f — the payer-facing description and the public URL LiqPay POSTs the authoritative charge result
    // to (the app's /platform/billing/callback — a deployment value). ApiBaseUrl is the LiqPay server-API
    // root the token charge is POSTed to; overridable so a non-prod environment can point elsewhere. The
    // price is NOT here — DEC-093/#4531 made it per-BillingPeriod (SubscriptionPlanPricing.PriceFor), read
    // from the subject's own subscription, never a single platform-wide amount.
    public string Description { get; set; } = "FlowOS Pro";
    public string ServerCallbackUrl { get; set; } = string.Empty;
    public string ApiBaseUrl { get; set; } = "https://www.liqpay.ua/";

    // #3211 — whether a LiqPay "sandbox" callback status may activate a REAL subscription. FALSE in prod (a
    // sandbox callback must be inert); a non-prod environment sets it true to run the flow end-to-end.
    public bool AllowSandboxSuccess { get; set; }
}
