// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ValueObjects;

// PERSISTED BY ORDINAL (`channel integer`), so this is append-only: a new value goes at the END,
// whatever reading order suggests. Inserting one in the middle renumbers every value after it and
// silently relabels rows already in the database — no exception, no failing test, no migration to point
// at (AGENTS.md; it cost us OccurrenceStatus, #3087). Every value carries its number in the source so a
// reader sees the numbering instead of inferring it from position.
public enum NotificationChannel
{
    Telegram = 1,
    Email = 2,

    // #3679 — what Messenger MEANT until now: an in-app record with no external transport. Kept as its
    // own value rather than reused, because #3680 gives Messenger a real Facebook/Instagram transport,
    // and the existing rows on it are internal first-run nudges that must not become candidates for
    // external sending retroactively. The migration moves them to InApp.
    Messenger = 3,

    // #3679 — the notification centre itself, as a channel. Delivery here is DISPLAY: a record is
    // delivered the moment the person can see it, so it does not wait on a dispatcher and does not sit
    // in Requested forever. It goes LAST because the column stores the ordinal — putting it beside
    // Messenger, where it reads more naturally, would renumber Messenger's existing rows into it.
    InApp = 4,

    // #7454 / DEC-264 (D22-P1) — Web Push (VAPID) through the existing service worker. An external transport like Telegram/Email, so it is dispatched (it waits
    // on a PushSubscription of the person's device, not on display). LAST, because the column stores the ordinal (header rule).
    WebPush = 5
}
