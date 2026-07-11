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
| initial loading | `flow-muted` text inside a `flow-panel[aria-busy]` — **not a skeleton**, plain text (see Discrepancies). |
| empty data | Dedicated empty-body message inside a `flow-panel`. |
| forbidden | Full-page swap to a `flow-state-panel[role=alert]` when tenant resolution fails — no partial shell leaks through. |
| mutation pending | Inspector actions disable via `_isMutating`; pagination buttons also disable during mutation. |
| mutation success / failure | Inline `role=status` message above master list (list actions) and inside inspector (cancel/open actions), styled success vs error via `flow-inline-message-*`. |
| validation failure | Cancel requires a non-empty reason code (`CanConfirmCancel`) before the confirm button enables — no submit-then-reject round-trip. |

## Discrepancies / backlog

- **No skeleton loading state** — page-canon §8 calls for a skeleton layout with zero layout shift; this page (and its siblings in this facet) show plain `flow-muted` loading text instead. Shared gap across the Admin facet's list pages: `FlowAdminList`'s `Loading` branch is itself only a text note (`src/Web/FlowOS.Web/Components/Shared/FlowAdminList.razor:9-12`), so the pages that moved onto it inherited the same gap — see [`../practitioners/spec.md`](../practitioners/spec.md). Worth a single fix once a canon skeleton primitive exists, not per-page.
- `flow-panel` (used throughout this facet) renders as a bordered, background-filled plane (`border:1px solid var(--line-1); background:var(--paper-1)`) — component-canon §2's "no card fills" law targets consumer/feed surfaces explicitly; Admin is its own archetype (tablet/laptop-first, transactional), so this may be an intentional archetype-level exception rather than a violation. Flagging for whoever ratifies the Admin visual language, not asserting it's wrong.
