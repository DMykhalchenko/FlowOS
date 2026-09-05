// SPDX-License-Identifier: Apache-2.0
using System.Collections.ObjectModel;
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// The platform-billing payment provider (#3180c) — how FlowOS talks to the provider to (a) capture a
// card-on-file through a hosted flow and (b) charge a stored recurring token for a renewal. Provider-
// agnostic on purpose: the Subscription aggregate and the webhook reconciliation never mention LiqPay.
// Driven by a SINGLE platform merchant credential (config), NOT a per-tenant one — this is the studio/
// practitioner → FlowOS context, isolated from the client → studio Payments module.
//
// Both methods only BUILD the signed request (base64 data + signature). Executing it — the browser POST
// for a hosted capture, the server POST for a token charge — and reconciling the async callback belong to
// the Web/scheduler slices (3180c-webhook / 3180d), which is why this layer is pure and fully testable.
public interface IBillingProvider
{
    // Where to send the browser to add/confirm a card-on-file, and how to get it there. The capture must
    // return a reusable token for future off-session renewals — LiqPay's action:pay + recurringbytoken,
    // Monobank's saveCardData — and NEVER a provider-driven subscription (that hands the schedule to the
    // acquirer and silently auto-enrolls the payer — DEC-067; FlowOS owns the charge schedule itself).
    //
    // ASYNC, and returning a destination rather than a signed blob, because the two acquirers we have do
    // not agree on either (#5162). LiqPay signs a payload locally and the browser POSTs it to a fixed
    // checkout URL — no I/O, and the URL is the same every time. Monobank has no such URL: the server
    // calls the acquirer's API, which MINTS one invoice page per purchase and answers with its address,
    // and the browser is then redirected there. A synchronous seam returning (data, signature) can express
    // the first and not the second, which is what ADR-0020's "adding an acquirer touches no command" did
    // not survive.
    Task<HostedCheckout> CreateHostedCaptureAsync(BillingChargeContext context, CancellationToken cancellationToken);

    // The renewal charge, driven server-side by the stored recurring token (the scheduler executes it).
    BillingProviderRequest BuildTokenChargeRequest(RecurringToken token, BillingChargeContext context);

    // A read-only status re-query for an order (#3212) — LiqPay action:status. Used to resolve an in-flight
    // charge whose callback was lost: it returns the authoritative result WITHOUT any possibility of a second
    // charge, so a stuck attempt is settled through the same reconcile path rather than re-posted.
    BillingProviderRequest BuildStatusRequest(string orderId);
}

// The signed payload a caller posts to the provider: opaque base64 data + its signature.
public readonly record struct BillingProviderRequest(string Data, string Signature);

// Where the buyer's browser must arrive to enter card details, and what it must carry to get in.
//
// Two shapes, because acquirers genuinely differ and the difference is not a detail of one page's markup:
// a FORM POST to a fixed checkout endpoint carrying signed fields (LiqPay), or a plain REDIRECT to a
// one-shot invoice page the acquirer minted for this purchase (Monobank). Modelled as "fields or no
// fields" rather than as an enum the UI switches on, so a third acquirer that needs a POST with different
// field names needs no new case anywhere: the page posts what it is handed.
//
// The URL is the ACQUIRER'S, and it arrives from here rather than from the page. A checkout address
// written into markup is an acquirer named where no seam can reach it — PlanComparisonPage carried
// liqpay.ua in an action= attribute, so the selection ADR-0020 built could be switched in configuration
// and the browser would still be sent to LiqPay (#5162).
public sealed record HostedCheckout(string Url, IReadOnlyDictionary<string, string> FormFields)
{
    // A capture the browser reaches by navigating — the acquirer already carries the purchase in the URL.
    public static HostedCheckout Redirect(string url) => new(url, ReadOnlyDictionary<string, string>.Empty);

    // A capture the browser reaches by POSTing the given fields to a fixed endpoint.
    public static HostedCheckout FormPost(string url, IReadOnlyDictionary<string, string> fields) => new(url, fields);

    // No fields to carry means nothing to POST. Not a stored flag: the fields ARE the discriminator, so the
    // two can never disagree.
    public bool IsRedirect => FormFields.Count == 0;
}

// Everything the provider needs to form one request. OrderId encodes the subject so the async callback can
// correlate (built by the caller). ResultUrl is where the browser returns after a hosted capture (null for
// a server-side token charge); ServerCallbackUrl is where the provider POSTs the authoritative result.
//
// ReceiptEmail (#4296) — where the fiscal receipt is emailed, expressed provider-agnostically ("where the
// receipt goes") rather than as a LiqPay rro_info field, matching this contract's own rule that the
// Subscription aggregate never mentions LiqPay. Null is a legitimate, expected state (no billing contact
// resolved for the subject yet) — the provider still fiscalizes the charge, it just cannot email anyone
// the receipt, so callers must not block a charge on this being absent.
public sealed record BillingChargeContext(
    Money Amount,
    string Description,
    string OrderId,
    string ServerCallbackUrl,
    string? ResultUrl = null,
    string? ReceiptEmail = null);
