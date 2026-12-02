// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// Why a platform-billing charge was initiated — the async callback's only signal of what transition the
// result should drive. NOT persisted (it lives inside the provider order_id, decoded at reconcile time),
// so — unlike the ordinal-backed billing enums — reordering is harmless; it is matched by name.
public enum BillingChargePurpose
{
    // A hosted-capture: the subject added a card-on-file and made the first real charge (action:pay +
    // recurringbytoken). A success saves the token and converts the trial to Active.
    Capture,

    // A server-side recurring charge against the saved token — a renewal the scheduler drove. A success
    // advances the paid period; a failure enters dunning.
    Renewal,

    // The scheduler's server-side token charge that converts a Trialing subject to paid at trial end (#3212)
    // — the card was already attached (AttachPaymentMethod), so it is a token charge, not a hosted capture.
    // Success → Activate; failure → the trial lapses to Suspended (owner ruling A: no paid grace).
    Conversion,

    // #11972 — a hosted capture bought while Pro was live (owner, 02.12: «якщо Pro діє, його можна продовжити»). A success
    // saves the card and extends: the new period starts where the current one ends (Subscription.CompleteExtension).
    // Matched by name in the order id, never persisted as a number, so appending it renumbers nothing stored.
    Extension,
}
