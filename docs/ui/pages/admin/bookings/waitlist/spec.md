# Waitlist (`/admin/bookings/waitlist`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/bookings/waitlist` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Bookings/WaitlistPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

> ⚠ **This surface is slated to FOLD into the Стрічка ring (#2473, smith 2026-07-11).** The `/admin/*` exception that licensed a dedicated management screen is retired: a management **list** is a **feed cell** (drum + `FlowCard` + item-open, next-move on the dock), and this route survives as a **redirect** — the same resolution `/practitioner/{spaces,payments,trust,calendar}` already took. Bulk operations move to a **selection-mode toggle** on the drum; volume is handled by **narrowing the window** (a date range), not by scaling a client-side filter. See page-canon §6 → *route → flow collapse*.
>
> **What that means for this spec:** it documents the surface **as it ships today** and stays accurate until the fold lands. Do not invest in it as a long-lived design (no new states, no new chrome) — and when the fold PR lands, rewrite this spec to describe the redirect + the cell, rather than annotating it.

## Purpose

A two-in-one waitlist tool: look up a specific client+slot entry (to inspect status or remove it), and separately add a client+slot pair to a slot's waitlist. Not a browsable waitlist list — every action starts from an explicit client+slot pair chosen via the pickers, there is no "show me the whole waitlist for this slot" view on this page.

## Component inventory

`FlowAppView` (`Master`-only — no `Inspector` slot; both forms live in the master column) · `FlowClientPicker` × 2 (independent lookup and join forms) · `FlowSlotPicker` × 2 · `FlowForm` · `FlowButton` (look up / leave / join) · status badge on the looked-up entry.

## Behaviour

- **Lookup section**: pick client + slot → fetch the waitlist entry (if any) for that pair. Shows status, queue position, joined/promoted/removed timestamps and (if removed) the removal reason code. A `Queued` entry can be left via a dedicated action.
- **Join section**: an entirely separate client + slot pair → adds them to that slot's waitlist, reporting the resulting queue position on success.
- The two forms share no state — picking a client in "join" does not affect "lookup" and vice versa.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| empty data (no entry found) | Lookup surfaces "no entry found" as an inline message, not a separate empty-state panel — since the lookup section always renders its own form regardless. |
| forbidden | Full swap to `flow-state-panel[role=alert]`. |
| validation failure | Both "look up" and "join" buttons stay disabled until their respective client+slot pair is fully selected. |
| mutation pending | "Looking up…"/"Saving…" label swaps; button disables. |
| mutation success | Join reports the assigned queue position inline; Leave clears the looked-up entry and confirms via inline message. |

## Discrepancies / backlog

- **No browsable list**: unlike the other Bookings-facet pages, this route offers no way to see the *entire* waitlist for a slot at a glance — only single client+slot lookups. If studio staff need to triage a slot's whole queue (e.g. to decide who to promote when a spot opens), this page doesn't support that workflow; may be an intentional scope boundary (promotion likely automatic server-side) or a genuine gap — flag for the Booking module owner rather than assume either way.
- The two independent forms (lookup vs. join) sharing one page without any visual separation beyond section headings could read as one form at a glance — worth a clearer divider/grouping treatment when this gets its washi pass, though that's a canon/visual note, not a functional one.
