# Shop products (`/admin/shop/products`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/shop/products` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Shop/ProductListPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin (master-detail list) |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | page-canon §8 (Admin archetype) — no dedicated TRC for Shop |
| **Status** | scaffolded — spec pending → this pass |

> ⚠ **This surface is slated to FOLD into the Стрічка ring (#2473, smith 2026-07-11).** The `/admin/*` exception that licensed a dedicated management screen is retired: a management **list** is a **feed cell** (drum + `FlowCard` + item-open, next-move on the dock), and this route survives as a **redirect** — the same resolution `/practitioner/{spaces,payments,trust,calendar}` already took. Bulk operations move to a **selection-mode toggle** on the drum; volume is handled by **narrowing the window** (a date range), not by scaling a client-side filter. See page-canon §6 → *route → flow collapse*.
>
> **What that means for this spec:** it documents the surface **as it ships today** and stays accurate until the fold lands. Do not invest in it as a long-lived design (no new states, no new chrome) — and when the fold PR lands, rewrite this spec to describe the redirect + the cell, rather than annotating it.

## Purpose

The studio's product catalogue (merch/retail, not classes) — a paginated `FlowAdminList` of product line-rows with a read-only inspector detail (category, price, stock, availability). Entry point to `/admin/shop/products/new`.

## Component inventory

`FlowAppView` (master/inspector split) · `FlowAdminList` of `pl-row` line-rows (category · name · stock/availability · price · chevron — the `FlowDataGrid` table was retired in #2020) · `FlowButton` (new product, pagination) · plain `<dl>` detail list.

## Behaviour

Auto-loads its first page on mount (`OnParametersSetAsync` → `LoadFirstPageAsync` once tenant resolves), same as `/admin/payments` (#2021) and `/admin/shop/orders`. Row click toggles a query-string-selected detail, same deep-link pattern as payments/CRM. A manual **"Load products"** retry button appears whenever the list is empty and not currently loading (covers both "never loaded" and "load failed" cases).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Auto-fetch on mount; `FlowAdminList Loading` renders a plain text note — no skeleton (facet-wide gap, see `../../practitioners/spec.md` and `../../schedule/spec.md`) |
| empty data | `FlowAdminList EmptyMessage` (`ProductList.EmptyText`) when the fetch succeeds with zero rows; retry button also covers "nothing loaded yet" |
| partial failure | Inline `flow-inline-message-error`; retry button re-appears since `_loaded` stays false |
| forbidden | Dedicated `flow-state-panel` (no tenant resolved) |

## Discrepancies / backlog

- ~~**DataGrid horizontal overflow at 390px (sitemap.md-flagged gap, not yet fixed)** — the grid has no `overflow-x` wrapper, so on narrow viewports it pushes the whole page wider instead of scrolling internally. Same gap on `/admin/shop/orders`.~~ **RESOLVED, twice over** — this page has no `FlowDataGrid` at all any more (retired for `FlowAdminList` line-rows in #2020, verified `src/Web/FlowOS.Web/Components/Pages/Admin/Shop/ProductListPage.razor:47-72`), and the grid CSS itself gained a scoped `overflow-x: auto` regardless (`src/Web/FlowOS.Web/wwwroot/css/app.css:1404-1407`, #897) (canon-rot sweep #2449).
- ~~Auto-load-on-mount here is inconsistent with `/admin/payments`'s manual-only load — no documented reason for the difference.~~ **RESOLVED (#2021)** — `/admin/payments` auto-loads its first page too; the inconsistency is gone and all three admin lists share one loading convention (canon-rot sweep #2449).
