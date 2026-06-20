# Feed projection & forward navigation

Trace ID: TRC-FEED-PROJECTION-001
Status: CONFIRMED (owner 2026-06-19). How feed-items relate to domain events, and the semantics of
navigation. Code read: `FlowFeed.razor` (generic `@typeparam TItem where TItem:IFeedItem`),
`IFeedItem.cs` (event-shaped contract). Related: TRC-FEED-VOCAB-001, TRC-SHELL-001.

---

## F1 — feed-item is a PROJECTION of an event, not the event

Everything in the system is an **event** (something in time: a client registered, a payment recorded,
a membership issued, presence marked, a class occurred — each has a time, a name, and the potential to
become a feed-item). A **feed-item is a projection / reaction of a domain event into a specific feed**
(a CQRS read-model row).

- One event → different feed-items in different feeds, or none.
- A feed-item carries its OWN presentation time (the feed-time), not necessarily the class time.
- A stack is a projection of a GROUP of events.
- Needs **projection rules**: which event projects into whose feed.

CODE: do NOT widen `IFeedItem` to cover everything. Split:
- a base feed-item contract (Id · Title · OccurredAt/feed-time · accent · status · primary-action ·
  source-ref);
- the current event-flavoured `IFeedItem` (StartUtc/EndUtc/Capacity/…) becomes one flavour.
Table screens (CRM client list, Schedule, Payments, Memberships, Notifications) become feed
projections, replacing FlowDataGrid as the default list surface. The card shows distinguishing
essentials only; email/phone/dates/amounts/ids live in DETAIL.

## F2 — navigation is movement TOWARD, never away

Not about whether a back control exists — about SEMANTICS. "Back" = movement FROM (retreat/undo);
correct = movement TOWARD a named place. A return control may look like a button but it **names the
destination** ("До списку клієнтів", "До розкладу"), not "← Назад". Aligns the Danko vector.

Three movements stay distinct:
1. through TIME (prev/next week/month = FlowFeed GoBack/GoForward — this is NOT navigation; keep it);
2. INWARD (list → detail);
3. TOWARD-PARENT (a named TOWARD link, not a back-arrow).

## F3 — header path is a decorative position indicator (for now)

The header path `flow › crm › …` is a DECORATIVE position indicator (overflow/collapse on narrow), with
NO clickable transitions yet. It replaces the duplicated title (the wasted-vertical "STUDIO / CRM"
double heading). Segment-click comes later when a route tree exists; route-hierarchy work is DEFERRED
(path is decorative → no tree needed yet).

## CODE / IMPLEMENTATION FLAGS
1. Split base feed-item vs event-flavoured IFeedItem; define projection rules (event → whose feed).
2. Per-day type-presence read-model for the calendar month projection (date → set of feed-types).
3. Return controls name their destination (TOWARD), never "Назад". Time prev/next stays as-is.
4. Header path decorative now; route tree later.

## Status
Confirmed. Feed-item = projection; navigation = toward; path = decorative for now.
