// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// The platform's OWN single LiqPay merchant credential (#3180c) — the account studios and practitioners
// pay their FlowOS subscription INTO. Bound from config/SOPS, NOT a per-tenant PaymentProviderConnection
// (that is the client→studio Payments context, kept separate). Empty keys are tolerated at bind time so
// the app boots unconfigured; signing throws a typed error only when a charge is actually attempted.
public sealed class PlatformBillingOptions
{
    public const string SectionName = "PlatformBilling";

    public string LiqPayPublicKey { get; set; } = string.Empty;
    public string LiqPayPrivateKey { get; set; } = string.Empty;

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
