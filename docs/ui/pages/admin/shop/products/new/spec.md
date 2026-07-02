# Create product (`/admin/shop/products/new`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/shop/products/new` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Shop/CreateProductPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin (create-form) |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | page-canon §8 (Admin archetype) — no dedicated TRC for Shop |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Add a new catalogue product — name, category, price (UAH), stock count — reached from `/admin/shop/products`'s "New product" action.

## Component inventory

`FlowCreatePanel` (title + parent back-link to `/admin/shop/products`) · `EditForm`+`DataAnnotationsValidator` · `FlowField`/`FlowInput` × 4 · per-field `ValidationMessage` · `FlowButton` (submit).

## Behaviour

Proper client-side validation: `[Required]`/`[MaxLength]` data annotations drive inline `ValidationMessage`s per field before submit is even attempted. Price is entered in UAH and converted to kopecks via `Money.FromUah` on submit. On success, navigates back to the list; no inline success confirmation is shown (the list itself is the confirmation).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| forbidden | Dedicated `flow-state-panel` (no tenant resolved) |
| validation failure | ✅ Per-field inline errors via `DataAnnotationsValidator`/`ValidationMessage` — the reference-quality example in this facet |
| mutation success | Full navigation back to `/admin/shop/products` — no toast/inline confirmation on this page itself |
| mutation failure | Inline `flow-inline-message-error` (domain error localized, or generic) |

## Discrepancies / backlog

- No inline success confirmation before navigating away — page-canon §8 allows either an inline confirm or a toast, but this page does neither; the user's only feedback is landing back on the (now-updated) list.
- This is the one form in the Payments/Shop group with *correct* per-field validation — contrast with `/admin/payments/checkout` and `/admin/shop/orders/new`, which gate submission via a computed boolean with no per-field messages. Worth using this page as the canon reference when fixing the other two.
