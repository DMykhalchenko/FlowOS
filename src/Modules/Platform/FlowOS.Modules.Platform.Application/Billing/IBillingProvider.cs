// SPDX-License-Identifier: Apache-2.0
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
    // The request the browser posts to LiqPay's checkout to add/confirm a card-on-file: action:pay +
    // recurringbytoken so the callback returns a reusable token for future off-session renewals. NEVER
    // action:subscribe (that silently enrolls the payer in provider-driven auto-charges — DEC-067; FlowOS
    // owns the charge schedule itself).
    BillingProviderRequest BuildHostedCaptureRequest(BillingChargeContext context);

    // The renewal charge, driven server-side by the stored recurring token (the scheduler executes it).
    BillingProviderRequest BuildTokenChargeRequest(RecurringToken token, BillingChargeContext context);

    // A read-only status re-query for an order (#3212) — LiqPay action:status. Used to resolve an in-flight
    // charge whose callback was lost: it returns the authoritative result WITHOUT any possibility of a second
    // charge, so a stuck attempt is settled through the same reconcile path rather than re-posted.
    BillingProviderRequest BuildStatusRequest(string orderId);
}

// The signed payload a caller posts to the provider: opaque base64 data + its signature.
public readonly record struct BillingProviderRequest(string Data, string Signature);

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
