# Calendar — month projection of the feed (guide & helper)

Trace ID: TRC-CALENDAR-001
Status: CONFIRMED (owner 2026-06-19). The calendar is the **MONTH PROJECTION of the same feed**, now
reached by its OWN dock button (TRC-SHELL-001 revision — no longer a Week/Month toggle inside Стрічка).
This doc keeps the month-projection drill-in mechanic. Mockup: `docs/ui/_mockup-15-calendar.html`.
Related: TRC-SHELL-001 (canonical), TRC-FEED-VOCAB-001, TRC-FEED-PROJECTION-001.

---

## What it is

A grid of dates (the month face of the feed). Each cell shows a **symbolic count of feeds** = the feed
TYPES present that date (заняття / платіж / нові учні) by icon/colour. Spines consistency: desktop =
bars + count; mobile = dots (per the TRC-SHELL-001 layout law).

## Drill-in: date → mini-menu → launch (owner)

- **Click a date → a mini-menu** opens to choose WHICH feed to launch. Menu items = **full icons +
  text + count** (e.g. "Заняття (2)"), not bare glyphs.
- Select a menu item → that typed feed launches. The mini-menu is the intermediate step; launching the
  feed is a SEPARATE step (do not auto-expand a stack in place).
- Menu placement follows the layout law: narrow → bottom sheet; wider → master-detail. The launched
  feed never coexists with the calendar grid on a narrow screen.

## Type icon shape

Feed-type icon = **squircle** (thin solid contour, rounded/cut-corner square, no fill, type icon inside
in the type colour). Distinct from the person ouroboros ring (TRC-AVATAR-OUROBOROS-001).

## CODE / IMPLEMENTATION FLAGS
1. Month projection = FlowFeed Month rendered as a grid; per-day type-presence read-model
   (date → set of feed-types) from projected events (TRC-FEED-PROJECTION-001).
2. Date → mini-menu (icons+text+count) → launch typed feed. Reuse the feed container.
3. Type encoding = small shared registry (class/pay/students/…), squircle icon + type colour. Mobile
   degrades spines → dots.
4. Layout via the TRC-SHELL-001 law (narrow=sheet, wide=master-detail); no server width branch.
5. Reached by its OWN dock button (not a toggle).

## Status
Confirmed as the month projection, reached by its own dock button. The date→mini-menu→launch drill-in
is retained.
