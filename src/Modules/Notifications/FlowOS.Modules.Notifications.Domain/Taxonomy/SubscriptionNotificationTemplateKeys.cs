// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// #4631 — the subscription subject's own lifecycle notices. Named `platform.subscription.*`, matching the
// domain error key prefix the Subscription aggregate already raises (e.g. "platform.subscription.
// invalid_transition"), since these four keys track that same aggregate's transitions one-for-one.
public static class SubscriptionNotificationTemplateKeys
{
    // A recurring charge failed. Sent before Suspend, at every dunning attempt (up to the policy limit) —
    // so a subject in the PastDue grace was told why, rather than discovering it only by re-opening Settings.
    public const string ChargeFailed = "platform.subscription.charge_failed";

    // Dunning exhausted (or a billing suspension) — Pro access just turned off, data preserved. Distinct
    // copy from ChargeFailed: this is the terminal notice, not a warning.
    public const string Suspended = "platform.subscription.suspended";

    // The trial ended with no confirmed payment method — nobody chose to leave, it simply lapsed.
    public const string TrialExpired = "platform.subscription.trial_expired";

    // #12093 / DEC-429 — the card on record can no longer be charged and Pro ends in three days. One reminder per end date.
    public const string CardMissing = "platform.subscription.card_missing";

    // #12093 — the paid period ended and there was no card to charge. Its own words (owner 07.12): TrialExpired speaks of a trial.
    public const string EndedWithoutCard = "platform.subscription.ended_without_card";

    // A period-limited discount ran out — the next charge resolves at the full list price.
    public const string DiscountExpired = "platform.subscription.discount_expired";

    // #5985/DEC-140 — the operator lifecycle actions. Every one notifies (item 10), same rule as the four
    // above, so these follow the identical outbox-consumer shape rather than a bespoke notify call.
    public const string TrialExtended = "platform.subscription.trial_extended";
    // DEC-320 (#7583) — the operator gave a subscription behind on payment its one «відстрочка»: the subject is told the day it runs to.
    public const string GraceGranted = "platform.subscription.grace_granted";
    public const string ChargeRetryRequested = "platform.subscription.charge_retry_requested";
    public const string DunningStopped = "platform.subscription.dunning_stopped";
    public const string DunningRestarted = "platform.subscription.dunning_restarted";
    public const string CancellationScheduled = "platform.subscription.cancellation_scheduled";
    public const string InvoiceSettlementConfirmed = "platform.subscription.invoice_settlement_confirmed";
    // DEC-415 (#12388) — the operator lifted their own suspension: the subject is told Pro or the row is back.
    public const string SuspensionLifted = "platform.subscription.suspension_lifted";
}
