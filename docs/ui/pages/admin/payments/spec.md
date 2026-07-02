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

Toolbar: status `FlowSelect` + explicit **Load** button (this list does **not** auto-load on mount — see Discrepancies) + **New checkout** action. Selecting a row opens its detail via a query-string `?id=` (shareable/deep-linkable, matches `/admin/crm` pattern). Pagination is manual prev/next, 20/page.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial | Empty list, no auto-fetch — user must press **Load** (see Discrepancies) |
| loading | Load button disabled + relabelled while `_isLoading` |
| empty data | List area renders nothing extra beyond the (empty) card list once `_loaded` — no explicit "no payments" empty-state copy |
| partial failure | Inline `flow-inline-message-error` above the list; list keeps whatever was previously loaded |
| forbidden | Dedicated `flow-state-panel` (no tenant resolved) |
| detail | Read-only `<dl>`, no mutation actions from this page |

## Discrepancies / backlog

- **No auto-load on mount**, unlike `/admin/shop/products` and `/admin/shop/orders`, which fetch their first page automatically in `OnParametersSetAsync`. A first-time visitor sees an empty toolbar-only screen until they notice and press **Load** — inconsistent with its sibling list pages.
- No explicit "no payments yet" empty-state message once loaded with zero results — page-canon §8 calls for a friendly empty-state with a next action; this list just renders nothing.
- Status filter options are the raw `PaymentStatus` enum names (`@s`), not localized labels.
