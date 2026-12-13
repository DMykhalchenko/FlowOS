// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// The acquirer's own callback vocabulary, translated into the one the reconcile core works in (#5041) —
// ADR-0020's named residual. Until this port existed, ReconcileBillingWebhookHandler base64-decoded JSON
// itself, read LiqPay's field names (order_id, status, token, sender_card_mask2, sender_card_type) and
// matched LiqPay's status words, so a second acquirer could NOT be adopted by writing infrastructure
// classes alone: its callback had to be reshaped into LiqPay's first, in the Application layer.
//
// This is the fourth seam of an acquirer, registered together with IBillingProvider,
// IBillingSignatureVerifier and IBillingHttpTransport for the same reason they are registered together —
// a half-swapped set signs with acquirer A and reads acquirer B's callbacks.
public interface IBillingCallbackTranslator
{
    // Which acquirer a card-on-file captured through this adapter belongs to. Not a per-callback fact: it
    // is who holds the recurring token, and it is why the reconcile handler no longer names an acquirer at
    // all when it saves a payment method.
    BillingProvider Provider { get; }

    // The webhook's raw payload, exactly as posted and already signature-verified by the caller.
    //
    // Two failure shapes, and they are NOT the same: a body this adapter cannot decode at all (bad
    // encoding, malformed JSON) throws, because it is a bug or a forgery that somehow passed verification.
    // A body that decodes but carries no status this acquirer recognizes must come back as Pending, NOT as
    // a throw and not as a Failure — Pending is neither applied nor deduped, so the eventual terminal
    // notification still lands. An absent ORDER ID is the one field with no safe answer: it reaches
    // ReconcileResultAsync, which throws platform.billing.order_unrecognized and so 500s the webhook into
    // the acquirer's retry loop. An acquirer that can post a callback without one needs that gap closed
    // before it is adopted.
    BillingCallbackResult Translate(string payload);

    // The synchronous body of a read-only status re-query (#3216), for the order the caller asked about —
    // the order id comes from OUR pending-charge marker, never from the response, so a provider that echoes
    // it differently cannot redirect a transition. Null means the shape was not recognized, which the
    // caller reads as "inconclusive: leave the charge in flight for the next sweep".
    BillingCallbackResult? TranslateStatusResponse(string orderId, string body);
}

// What the reconcile core works on, in place of a provider payload. CardToken/CardLast/CardBrand are
// present only on a hosted-capture callback — the reusable-token fields that make a card storable.
//
// CardLast is the tail the acquirer DISCLOSES, already extracted from whatever mask format it uses: LiqPay's
// sender_card_mask2 ("473118*50") discloses two digits, another acquirer may disclose four. The core stores
// what it is given and never re-derives it — a shortening rule that belonged to one acquirer would silently
// truncate the next one's tail into a number no cardholder recognizes.
//
// StatusKey is the acquirer's OWN terminal status word, opaque to the core and used for exactly one thing:
// the second half of the (order_id, status) idempotency key. It is carried rather than replaced by Outcome
// because two distinct provider words that both classify as Failure must still dedup separately, exactly as
// they did when the handler read the raw status.
public sealed record BillingCallbackResult(
    string OrderId,
    string StatusKey,
    BillingChargeOutcome Outcome,
    string? CardToken = null,
    string? CardLast = null,
    string? CardBrand = null,
    long? AmountKopecks = null,
    long? RefundedKopecks = null);

// How the acquirer's status maps onto the only three answers the reconcile core acts on. Pending is not
// "unknown to us" — it is "not terminal", and it is deliberately neither applied nor deduped so the
// eventual terminal notification (a different status, hence a distinct dedup key) still lands. Not
// persisted anywhere, so it carries none of the ordinal constraints a stored enum does.
public enum BillingChargeOutcome
{
    Pending,
    Success,
    Failure,

    // #12828 — the money went back. Not a failed charge: nothing about the subscription's state follows from it.
    Refunded,
}
