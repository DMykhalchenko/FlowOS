# Schedule list (`/admin/schedule`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/schedule` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Schedule/ScheduleListPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 (master-detail) |
| **Status** | scaffolded — spec pending → this pass |

> ⚠ **This surface is slated to FOLD into the Стрічка ring (#2473, smith 2026-07-11).** The `/admin/*` exception that licensed a dedicated management screen is retired: a management **list** is a **feed cell** (drum + `FlowCard` + item-open, next-move on the dock), and this route survives as a **redirect** — the same resolution `/practitioner/{spaces,payments,trust,calendar}` already took. Bulk operations move to a **selection-mode toggle** on the drum; volume is handled by **narrowing the window** (a date range), not by scaling a client-side filter. See page-canon §6 → *route → flow collapse*.
>
> **What that means for this spec:** it documents the surface **as it ships today** and stays accurate until the fold lands. Do not invest in it as a long-lived design (no new states, no new chrome) — and when the fold PR lands, rewrite this spec to describe the redirect + the cell, rather than annotating it.

## Purpose

Host-facing schedule management: browse existing class slots and drill into one to check availability, open it for booking, or cancel it. Entry point for `/admin/schedule/new`.

## Component inventory

`FlowAppView` (master-detail shell, `Toolbar`/`Master`/`Inspector` slots) · `FlowCard` (one per slot in the master list, wraps `ScheduleSlotFeedItem`) · `FlowButton` (toolbar "new slot", pagination prev/next, inspector actions) · `FlowField` + `FlowInput` (inline cancel-reason capture inside the inspector, not a separate route).

## Behaviour

- **Master**: paginated list of slots (20/page) as `FlowCard`s; selecting one opens the inspector via a `?id=` query param (shareable/deep-linkable selection, not local-only state).
- **Inspector**: slot detail (title, start/end in studio-local time, capacity, status badge, live availability on demand via a "check" action) plus two conditional actions — "open for booking" (only while `Status == "Draft"`) and "cancel" (hidden once `Cancelled`), the latter gated behind a reason-code field before it submits.
- Toolbar "new slot" action navigates to `/admin/schedule/new`.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Skeleton rows from `FlowAdminList` (§2451) — matches a real row's dimensions, 150ms show-delay so a fast load never flashes it. |
| empty data | Dedicated empty-body message inside a `flow-panel`. |
| forbidden | Full-page swap to a `flow-state-panel[role=alert]` when tenant resolution fails — no partial shell leaks through. |
| mutation pending | Inspector actions disable via `_isMutating`; pagination buttons also disable during mutation. |
| mutation success / failure | Inline `role=status` message above master list (list actions) and inside inspector (cancel/open actions), styled success vs error via `flow-inline-message-*`. |
| validation failure | Cancel requires a non-empty reason code (`CanConfirmCancel`) before the confirm button enables — no submit-then-reject round-trip. |

## Discrepancies / backlog

- ~~**No skeleton loading state**~~ **RESOLVED (#2451).** `FlowAdminList`'s `Loading` branch now renders skeleton rows (`.fal-skel`, matching a real row's `--accent`-derived dimensions, shimmer + 150ms show-delay) instead of a plain text note — fixed once at the primitive, closing the gap for every list page built on it, including [`../practitioners/spec.md`](../practitioners/spec.md).
- `flow-panel` (used throughout this facet) renders as a bordered, background-filled plane (`border:1px solid var(--line-1); background:var(--paper-1)`) — component-canon §2's "no card fills" law targets consumer/feed surfaces explicitly; Admin is its own archetype (tablet/laptop-first, transactional), so this may be an intentional archetype-level exception rather than a violation. Flagging for whoever ratifies the Admin visual language, not asserting it's wrong.
