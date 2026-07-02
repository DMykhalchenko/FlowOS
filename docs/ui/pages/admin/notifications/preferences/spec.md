# Notification preferences (`/admin/notifications/preferences`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/notifications/preferences` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Notifications/NotificationPreferencesPage.razor` |
| **Layout** | AdminDisciplineGateLayout (nests `MainLayout` — see `../spec.md` Discrepancies) |
| **Auth** | gate / auth — tenant-resolved only; **no explicit role check** (see Discrepancies) |
| **Archetype** | Admin — see [`../../../../archetypes.md`](../../../../archetypes.md) |
| **Mockup** | `./mockup.html` |
| **Эталон** | N/A |
| **Status** | washi-done — this pass |

## Purpose

Per-client notification-type × channel opt-in matrix. A studio staff member picks a client, then sees a checkbox grid (notification type rows × channel columns) they can toggle cell-by-cell, each toggle persisted independently.

## Component inventory

`FlowClientPicker` (selects the client whose preferences are shown) · native `<table class="flow-table">` for the type×channel grid · `FlowCheckbox` per cell (with an inline "…" saving indicator and inline per-cell error text).

## Behaviour

Selecting a client loads that client's preference rows (`GetPreferencesAsync`) and derives the distinct notification-type list from the returned rows (types with **no** preference row yet simply don't appear — see Discrepancies). Each checkbox toggle calls `SetPreferenceAsync` independently and tracks per-cell `_saving`/`_cellErrors` state, so one failing cell doesn't block or roll back the others.

## Required states (page-canon §8)

| State | Trigger | Behaviour in code |
|---|---|---|
| forbidden | Tenant claim doesn't resolve | `flow-state-panel[role=alert]`, access-unavailable copy. |
| empty / not-yet-loaded | No client selected yet | Just the `FlowClientPicker`; no matrix, no empty-state copy for "pick a client first". |
| ready | Client selected, preferences loaded | Type × channel table renders. |
| per-cell saving | A checkbox toggle in flight | That cell shows a muted "…" alongside the checkbox; other cells stay interactive. |
| per-cell error | `SetPreferenceAsync` returns non-success | Inline error text in that cell's `Title`/error span; checkbox reverts (no optimistic commit past the failed call). |
| load error | `GetPreferencesAsync` throws or fails | Page-level `flow-inline-message-error`; no matrix shown. |

No page-level `partial failure` state exists for a load that partially succeeds — a matrix load either fully populates `_notificationTypes`/`_matrix` or shows the error message with nothing.

## Discrepancies / backlog

- **No role gate**, unlike the sibling `/admin/notifications` (which restricts to `FlowOSRoles.Host` via an explicit `AllowedRoles` check). This page only resolves the tenant claim — any authenticated tenant member reaches it. Worth confirming with the domain owner whether that's intentional (preferences are lower-stakes than dispatch) or a gap.
- **Notification types with zero preference rows never appear** in the grid (the type list is derived purely from existing `NotificationPreferenceDto` rows, not from a canonical `NotificationType` enum/registry) — a client with no preferences saved yet sees an empty table with no explanatory copy, not a real "no types configured yet" empty-state.
- No skeleton-loading — matrix appears once `_loaded` flips true, no interim placeholder.
