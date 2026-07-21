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
}
