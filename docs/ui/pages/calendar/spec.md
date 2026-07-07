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

The **Календар** dock destination — "the desktop with links" (page-canon §4): a month grid where each day carries type-spines, drilled in two steps (date → typed-feed mini-menu → launch). This page is a thin host: it resolves the caller's actor identity and hands a `LoadItems` delegate to the shared `FlowMonthGrid` component, which owns the actual grid rendering, drill-in, and per-item states described in component-canon §5.

## Component inventory

`FlowMonthGrid<TItem>` (generic over `IEventFeedItem`) — the canonical `FlowCalendar` month-grid host (component-canon §5: rounded day cells, fixed-position day number, up to 5 stacked type-spines + `+N` overflow, today/active-date tone lift, date→type-menu→typed-feed drill-in via `FlowMasterDetail`, §6b). The type-menu is **role-specific**: teacher/host adds a **«Створити заняття» assist row** as the last item; student's menu has **no create**, and instead adds a **«Знайти заняття» assist row**. The launched typed-feed's rows reuse the feed row law (component-canon §6: person-focus, element-tinted avatar, flat list). No other markup on this page besides the "no context" fallback message.

## Behaviour

- Resolves the caller's `PlatformActorId` from the `FlowClaimTypes.PlatformActorId` claim on `OnParametersSetAsync`.
- If resolved: renders `FlowMonthGrid` with `LoadItems="FeedStore.GetLoader(_actorId.Value)"` (the same `IActiveFeedStore` the Стрічка tabs use) and a localized empty message (`Calendar.Empty`).
- If unresolved (claim missing after the auth check has already passed): shows a plain `Feed.NoContext` message instead of the grid.
- All actual data loading, month navigation, and drill-in interaction is owned by `FlowMonthGrid` — this page has no loading/error handling of its own beyond the identity-resolution branch above.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading / background refresh / empty / partial failure | **Delegated to `FlowMonthGrid`** — this page does not implement any of these itself; see `FlowMonthGrid`'s own component-canon §5 contract when that component gets its own spec (component-canon consolidation, tracked separately). |
| unauthorized (401) | Handled upstream by the base `[Authorize]` attribute (redirect to sign-in) — never reaches this page's code. |
| identity claim missing (`_actorId is null`) | Plain text `Feed.NoContext` message, no grid rendered. **Not** the same as unauthorized (auth already succeeded) — see Discrepancies. |

## Discrepancies / backlog

- The "no context" state (`_actorId is null && _initialized`) reads like a degraded/edge condition (an authenticated session whose `PlatformActorId` claim didn't resolve), not a normal product state — it has no retry action and no explanation of what went wrong or what to do next, unlike the `partial failure` states this facet's list pages (`/me/bookings`, `/me/history`) at least surface with a retry button. Worth deciding whether this should redirect to re-authentication, show a support contact (page-canon §8's "tenant missing/suspended" pattern), or is truly unreachable in practice.
- This page carries none of `FlowMonthGrid`'s own states in its markup — accurate documentation of the actual loading/empty/error behaviour a user sees here depends on that component's own spec, which doesn't exist yet (tracked under the components consolidation, not this facet).
