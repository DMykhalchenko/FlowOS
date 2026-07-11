# Notifications (`/admin/notifications`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/notifications` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Notifications/NotificationsPage.razor` |
| **Layout** | AdminDisciplineGateLayout (nests `MainLayout` — see Discrepancies) |
| **Auth** | gate / auth — restricted to `FlowOSRoles.Host` (`AllowedRoles` set in code; a non-Host lands on the Forbidden state, not a 403 redirect) |
| **Archetype** | Admin — see [`../../../archetypes.md`](../../../archetypes.md) (§ discrepancy below) |
| **Mockup** | `./mockup.html` |
| **Эталон** | N/A |
| **Status** | washi-done — this pass |

> ⚠ **This surface is slated to FOLD into the Стрічка ring (#2473, smith 2026-07-11).** The `/admin/*` exception that licensed a dedicated management screen is retired: a management **list** is a **feed cell** (drum + `FlowCard` + item-open, next-move on the dock), and this route survives as a **redirect** — the same resolution `/practitioner/{spaces,payments,trust,calendar}` already took. Bulk operations move to a **selection-mode toggle** on the drum; volume is handled by **narrowing the window** (a date range), not by scaling a client-side filter. See page-canon §6 → *route → flow collapse*.
>
> **What that means for this spec:** it documents the surface **as it ships today** and stays accurate until the fold lands. Do not invest in it as a long-lived design (no new states, no new chrome) — and when the fold PR lands, rewrite this spec to describe the redirect + the cell, rather than annotating it.

## Purpose

Manual notification dispatch + a pending-request queue for studio staff (Host). Lets a Host pick a channel + template, target a client (`FlowClientPicker`), optionally supply a correlation key for templates that need one, and send; the page then re-lists pending requests.

## Component inventory

`FlowSelect` (channel, template) · `FlowClientPicker` (recipient) · `FlowInput` (correlation key, shown only when the selected template requires one) · `FlowButton` (submit + retry) · `FlowDataGrid` (pending-requests table: template, recipient, channel, correlation, requested-at, status badge) · `flow-status-badge` for both the header count and per-row status.

## Behaviour

Primary action: request a notification (channel + template + recipient, conditionally + correlation key) via `RequestNotificationAsync`; on success the form clears and the pending list reloads. The template/channel/recipient/correlation combination gates `CanSubmit` — the button stays disabled until the form is valid. `FormatTemplateKey`/`FormatTypedRef` turn dot-namespaced internal keys (`attendance.present`) and typed refs (`client:<guid>`) into readable labels for the grid, never raw internal identifiers.

## Required states (page-canon §8)

| State | Trigger | Behaviour in code |
|---|---|---|
| initial loading | `OnParametersSetAsync` before the tenant/role check resolves | Plain `flow-panel[aria-busy]` + "Loading…" text — no skeleton (same gap as #1872 facet). |
| forbidden | User isn't in `AllowedRoles` or has no tenant claim | Dedicated `flow-state-panel[role=alert]` — access-unavailable copy, no dock/back-link out. |
| error | `GetPendingAsync` throws or returns non-success | `flow-state-panel[role=alert]` + retry `FlowButton`. |
| empty data | `_pending.Count == 0` after a successful load | Dedicated empty-state panel ("no pending requests"), separate from the form above it. |
| validation failure | `RequestAsync` returns a non-success result | Inline warning message (`flow-inline-message-warning`) under the form; form stays editable, no navigation. |
| mutation success | `RequestAsync` succeeds | Inline success message naming the recipient; list reloads. |

## Discrepancies / backlog

- **Archetype drift:** `archetypes.md`'s "Admin" archetype describes a sidebar + topbar + right-rail shell (`[sidebar: paper-deep, brand seal, nav...] [main: topbar + content + rail]`). The actual `AdminDisciplineGateLayout` (`Components/Layout/AdminDisciplineGateLayout.razor`) is a thin gate check that nests **`MainLayout`** — the same top-bar + floating nav-dock shell used everywhere else, no sidebar/rail. This spec documents the shell as built (MainLayout chrome), not the archetype doc's aspirational sidebar. Flag for an archetypes.md reconciliation pass; not fixed here.
- No skeleton-loading state anywhere in this page (plain text), matching the same gap already flagged across the #1872 facet.
- The channel `<FlowSelect>` renders `NotificationChannel` enum values directly as option text (`@channel`) — not localized, unlike the rest of the page's copy (all via `Localizer`/`Shared`). Minor i18n gap.
