# Shop orders (`/admin/shop/orders`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/shop/orders` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Shop/OrderListPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin (master-detail list) |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | page-canon §8 (Admin archetype) — no dedicated TRC for Shop |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The studio's shop order ledger — paginated `FlowDataGrid` (total, status, placed-at), opening a detail with line items and a **Cancel** action (unless already cancelled). Entry point to `/admin/shop/orders/new`.

## Component inventory

`FlowAppView` (master/inspector split) · `FlowDataGrid<OrderDto>` · line-item rows in the inspector · `FlowButton` (new order, cancel, pagination).

## Behaviour

Auto-loads on mount like `/admin/shop/products`. Two independent inline-message slots — one for the list (load failures) and one scoped to the inspector (cancel outcome) — so a failed cancel doesn't clobber the list's own status message. Cancel is hidden once an order's status is `"Cancelled"`.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading / empty / partial failure | Same pattern as `/admin/shop/products` (`EmptyText`, list-scoped inline error) |
| forbidden | Dedicated `flow-state-panel` (no tenant resolved) |
| mutation (cancel) success | Inspector-scoped success message; row updates in place in both the list and inspector |
| mutation (cancel) failure | Inspector-scoped error message; list is unaffected |
| DataGrid at 390px | The grid scrolls internally rather than pushing the page wide — `.flow-data-grid.rz-data-grid { max-width: 100%; overflow-x: auto }` (`app.css:1404-1407`, #897) |

## Discrepancies / backlog

- ~~Same DataGrid horizontal-overflow gap at 390px as `/admin/shop/products` (sitemap.md-flagged, not yet fixed in code) — this mockup shows the corrected scrollable version.~~ **RESOLVED (#897)** — the grid CSS gained a scoped `overflow-x: auto` (`src/Web/FlowOS.Web/wwwroot/css/app.css:1404-1407`), so the `FlowDataGrid` this page still uses scrolls inside its own box and the page no longer overflows horizontally (canon-rot sweep #2449).
- Cancelling an order has no confirmation step (destructive action fires immediately on click) — page-canon doesn't mandate a confirm dialog universally, but a destructive, non-undoable action like this is a reasonable candidate; flag for product review rather than assume.
