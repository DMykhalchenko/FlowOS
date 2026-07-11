# Payments list (`/admin/payments`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/payments` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Payments/PaymentListPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin (master-detail list) |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | page-canon §8 (Admin archetype) — no dedicated TRC for Payments |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The studio's payment ledger — paginated list of `PaymentDto` records with a status filter, opening a read-only detail (amount, description, status, created/completed timestamps) in the inspector. Entry point to `/admin/payments/checkout` (manual checkout generation).

## Component inventory

`FlowAppView` (master/inspector split) · `FlowSelect` (status filter) · `FlowButton` (load/paginate/new-checkout) · `FlowCard` per row (via `PaymentFeedItem` projection) · plain `<dl>` detail list in the inspector.

## Behaviour

The first page auto-loads on entry (`OnParametersSetAsync`, #2021), matching `/admin/shop/products` and `/admin/shop/orders`. Toolbar: status `FlowSelect` + a **Load** button that re-queries with the filter + **New checkout** action. Selecting a row opens its detail via a query-string `?id=` (shareable/deep-linkable, matches `/admin/crm` pattern). Pagination is manual prev/next, 20/page.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial | First page auto-fetched on entry (#2021); **Load** re-queries with the current status filter |
| loading | Load button disabled + relabelled while `_isLoading` |
| empty data | Filled empty-state (`flow-page-empty`): `PaymentList.EmptyText` + a **New checkout** action (`PaymentListPage.razor:58-67`) |
| partial failure | Inline `flow-inline-message-error` above the list; list keeps whatever was previously loaded |
| forbidden | Dedicated `flow-state-panel` (no tenant resolved) |
| detail | Read-only `<dl>`, no mutation actions from this page |

## Discrepancies / backlog

- ~~**No auto-load on mount**, unlike `/admin/shop/products` and `/admin/shop/orders`. A first-time visitor sees an empty toolbar-only screen until they press **Load**.~~ **RESOLVED (#2021)** — the first page auto-loads in `OnParametersSetAsync`; the toolbar **Load** button now only re-queries with the status filter, verified `src/Web/FlowOS.Web/Components/Pages/Admin/Payments/PaymentListPage.razor:175-181` (canon-rot sweep #2449).
- ~~No explicit "no payments yet" empty-state message once loaded with zero results — page-canon §8 calls for a friendly empty-state with a next action; this list just renders nothing.~~ **RESOLVED (#2021)** — a zero-result load renders `PaymentList.EmptyText` plus a **New checkout** action, verified `PaymentListPage.razor:58-67` (canon-rot sweep #2449).
- Status filter options are the raw `PaymentStatus` enum names (`@s`), not localized labels.
