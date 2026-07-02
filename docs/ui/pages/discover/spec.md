# Discover (`/discover`) — page spec

| field | value |
|---|---|
| **Route** | `/discover` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/DiscoverPage.razor` |
| **Layout** | MainLayout (root `_Imports.razor`, no override) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — "Top-level authenticated" per page-canon §8's layout-selection matrix (listed alongside the calendar home). |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-FEED-PROJECTION-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Browse bookable slots across the platform (not scoped to one studio) and jump straight into booking one. **Ratified IA note (2026-07-02, Danylo/Zenbook/Tesseract):** this is a **standalone browse page**, not a `FeedGroupPolicy` feed-group tab — it wraps `DiscoveryFeedSource` (a `Web/Feed/*FeedSource.cs`-shaped provider, page-canon §7's projection contract) through `FlowCalendarGrid`, but is never registered in `FeedGroupPolicy.Resolve`. It sits architecturally between "a feed" and "a calendar", closer to a calendar-flavoured view over a feed source than either a page-canon PAGE in the traditional sense or a Стрічка tab.

## Component inventory

`FlowCalendarGrid<DiscoverySlotFeedItemDto>` — a grid host generic over `DiscoverySlotFeedItemDto` (distinct from the month-grid `FlowMonthGrid<IEventFeedItem>` used on `/calendar`; both are `FlowCalendar`-family per component-canon §5, but this one is item-selection-driven rather than date-drill-in-driven). No other page chrome — the page is a single-component wrapper.

## Behaviour

- `LoadSlots(from, to)` delegates directly to `DiscoveryFeedSource.GetAsync`.
- Selecting a slot (`OnItemSelected`) navigates to `/s/{StudioSlug}/book/{SlotId}` — the public booking flow (already spec'd, `docs/ui/pages/s/[Slug]/book/[SlotId]/`, #1872) — but only when the item carries a non-empty `StudioSlug`; a slot with an empty slug is a silent no-op (see Discrepancies).
- No identity/context resolution of its own (unlike `/calendar`, `/me/feed`) — no `_actorId` branch, no "no context" fallback.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading / empty / partial failure | **Delegated to `FlowCalendarGrid`** — this page implements none of these itself. `EmptyMessage` is supplied as `Discover.Empty`, forwarded straight through. |
| unauthorized (401) | Handled upstream by the base `[Authorize]` attribute. |

## Discrepancies / backlog

- **Silent no-op on empty `StudioSlug`.** `NavigateToBooking` guards with `if (!string.IsNullOrEmpty(item.StudioSlug))` and does nothing otherwise — a slot the discovery source returned with no studio slug produces a click that visibly does nothing, no error, no disabled affordance. Either the source should never emit such items, or the item should render disabled/non-interactive with an explanation.
- This page has no relationship to the authenticated user's own facet/role at all (no `FacetRoutes`, no role-gated content) despite requiring auth — worth confirming that's intentional (a browse surface open to any authenticated role) rather than an oversight.
- Per the IA ratification note above: if a future increment wants Discover to become a genuine `FeedGroupPolicy` tab (folded into Стрічка), that is a product decision, not a documentation fix — this spec documents the page as implemented today.
