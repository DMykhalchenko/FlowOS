// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// #5719 — ExistsForCorrelationAsync's default rule ("a terminal Sent/Failed row must not permanently
// block a later, deliberate resend under the same correlation key") is right for a caller that decides
// itself when a resend is due. The three reminder sweepers in epic #5591 (#5623/#5624/#5625) do not: they
// re-derive "due" from live state on every tick with no reminder flag of their own, and rely on this check
// as their ONLY idempotency record — "fires once per subject per deadline" (the epic's own criterion) means
// once ever per correlation key, not merely once while the row is still Requested. For these template keys
// ANY existing row (any status) on the same correlation key is the duplicate — the same treatment the InApp
// channel already gets for a structurally different reason (there, the row IS the notification).
//
// Keys are literal, matching how NotificationTaxonomy already duplicates each sweeper's own TemplateKey
// constant — Domain must not reference Web, where the sweepers live (layering, AGENTS.md).
public static class OneShotReminderTemplates
{
    private static readonly HashSet<string> Keys = new(StringComparer.Ordinal)
    {
        "booking.reminder.upcoming",
        "booking.reminder.leader",
        "attendance.occurrence_needs_closing",
        "attendance.occurrence_needs_closing_escalation",
        "payment.client_checkout_abandoned",
        // #8129 — not a sweeper, but the same need: the e-mail dedup index covers only a Requested row, so after the first notice was SENT a replay of the outbox message
        // would send a second one. The correlation key is {bookingId}:{changeId}, so "any existing row" is exactly "this person was already told of this edit".
        "booking.terms_changed",
        // #12093 — ProCardMissingReminderSweeper: hourly over the same three days, one reminder per subscription and end date.
        "platform.subscription.card_missing",
        // #10483 — ReplyDeadlineReminderSweeper: one reminder per action item, whatever the number of sweeps that see its deadline inside the lead.
        ReplyDeadlineReminder.TemplateKey,
    };

    public static bool Contains(string templateKey) => Keys.Contains(templateKey);
}
