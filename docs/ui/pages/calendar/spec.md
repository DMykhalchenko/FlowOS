# Calendar home (`/calendar`) — page spec

| field | value |
|---|---|
| **Route** | `/calendar` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/CalendarPage.razor` |
| **Layout** | MainLayout (root `_Imports.razor`, no override) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — **SHELL-tier**: `FacetRoutes.Home` maps the Host facet here (`Host → /calendar`), and page-canon §4/§6 name Календар as "the desktop" — the second of the three OS-shell dock destinations (Стрічка · **Календар** · Профіль). Heavier canon obligations than an ordinary page: the month-grid rules of component-canon §5, the layout law of page-canon §2, and the dock destination binding of §1 all apply here. |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 · TRC-CALENDAR-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The **Календар** dock destination — "the desktop with links" (page-canon §4): a month grid where each day carries type-spines, drilled in steps (date → the day's classes as feed rows → selecting a class opens its **EventDetail**, #2245). This page is a thin host: it resolves the caller's actor identity, hands a `LoadItems` delegate to the shared `FlowCalendar` component (which owns grid rendering, the day-panel, and per-item states — component-canon §5), and wraps it in a `FlowMasterDetail` (`Sheet="true"`) whose `Detail` slot renders `EventDetail` on the selected slot — the same item-open pattern as `pages/me/feed`.

## Component inventory

`FlowCalendar<TItem>` (generic over `IEventFeedItem`) — the consolidated calendar (component-canon §5: rounded day cells, fixed-position day number, up to 5 stacked type-spines + `+N` overflow, today/active-date tone lift; date → day-panel → class-select drill-in). The day-panel lists that day's classes as **feed rows** (component-canon §6: person-focus, element-tinted avatar, flat list) plus a **role-specific assist row** — teacher/host: «Створити заняття»; student: «Знайти заняття». Selecting a class raises `OnItemSelected`; this page holds the selected slot id and renders `EventDetail` in the `FlowMasterDetail` `Detail` slot (#2245).

**#2564 — the `cal-top`/`cal-nav-link` pill to `/practitioner/venues` is retired.** The calendar is where a class is placed in time; it is not where a place is described (name, capacity, equipment, welcomed disciplines) — that category error is what put hall authoring here in the first place, back when a studio could exist with no space at all and the calendar was the only room with a door (#2534/#2603 closed that hole: every studio is provisioned with a default space now). Space management is reachable from the Settings ring's **«Простори»** category (page-canon §5a) and from the host onboarding wizard's own first-space step (`docs/ui/pages/onboarding/host/spec.md`) instead. The calendar keeps only the hall **lane** — a class's placement in a space, a *use* of it, never its authoring — once that lane view is built (currently unimplemented; `HostCalendarClient.GetCalendarAsync`'s lane shape exists in the Web client but nothing renders it yet). Until then the calendar's master-detail wrapper and the "no context" fallback are the only markup — no hall-related affordance of any kind.

## Behaviour

- Resolves the caller's `PlatformActorId` from the `FlowClaimTypes.PlatformActorId` claim on `OnParametersSetAsync`.
- If resolved: renders `FlowCalendar` (inside a `FlowMasterDetail`) with `LoadItems="FeedStore.GetAggregateLoader(...)"` (the same `IActiveFeedStore` the Стрічка tabs use), a `Role` resolved from the actor's claims (Creator for teacher/host, else Consumer), and a localized empty message (`Calendar.Empty`).
- Selecting a class (`OnItemSelected`) sets `_selectedSlot`; the `Detail` slot renders `<EventDetail SlotId=... OnClose=... OnBookingChanged=... />`. Closing (dock «Закрити») clears the selection.
- If unresolved (claim missing after the auth check has already passed): shows a plain `Feed.NoContext` message instead of the grid.
- All data loading, month navigation, the day-panel, and drill-in interaction is owned by `FlowCalendar` — this page has no loading/error handling of its own beyond the identity-resolution branch above and the selected-slot state.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading / background refresh / empty / partial failure | **Delegated to `FlowCalendar`** — this page does not implement any of these itself; see `FlowCalendar`'s [spec](../../components/FlowCalendar/spec.md) + component-canon §5 contract. The event-detail states (loading/error/not-found) belong to [`EventDetail`](../../components/EventDetail/spec.md). |
| unauthorized (401) | Handled upstream by the base `[Authorize]` attribute (redirect to sign-in) — never reaches this page's code. |
| identity claim missing (`_actorId is null`) | Plain text `Feed.NoContext` message, no grid rendered. **Not** the same as unauthorized (auth already succeeded) — see Discrepancies. |

## Discrepancies / backlog

- The "no context" state (`_actorId is null && _initialized`) reads like a degraded/edge condition (an authenticated session whose `PlatformActorId` claim didn't resolve), not a normal product state — it has no retry action and no explanation of what went wrong or what to do next, unlike the `partial failure` states this facet's list pages (`/me/bookings`, `/me/history`) at least surface with a retry button. Worth deciding whether this should redirect to re-authentication, show a support contact (page-canon §8's "tenant missing/suspended" pattern), or is truly unreachable in practice.
- This page carries none of `FlowCalendar`'s own states in its markup — the loading/empty/error behaviour a user sees here is documented in that component's [spec](../../components/FlowCalendar/spec.md).
