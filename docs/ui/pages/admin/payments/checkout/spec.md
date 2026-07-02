# Generate checkout (`/admin/payments/checkout`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/payments/checkout` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Payments/CheckoutPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin (create-form) |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | page-canon §8 (Admin archetype) — no dedicated TRC for Payments |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Manually generate a LiqPay checkout for a client — order id, amount, description, callback/return URLs — reached from `/admin/payments`'s "New checkout" action.

## Component inventory

`FlowClientPicker` · `FlowField`/`FlowInput` (order id, amount, description, callback URL, return URL) · `FlowButton` (back-link, submit) — **no `FlowForm`/`EditForm` validation wrapper for per-field errors** (see Discrepancies).

## Behaviour

Submit is gated by a computed `CanSubmit` (client selected + all text fields non-empty + amount parses as a positive integer of kopecks). On success, renders the generated `Data`/`Signature` payload in two read-only textareas plus a "redirect hint" — this is a manual-integration surface, not an automatic redirect to LiqPay.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| forbidden | Dedicated `flow-state-panel` (no tenant resolved) |
| validation failure | **Gap** — submit button just stays disabled; no per-field inline errors (contrast `/admin/shop/products/new`, which uses `DataAnnotationsValidator`) |
| mutation success | Inline success message + generated `Data`/`Signature` shown in read-only textareas |
| mutation failure | Inline `flow-inline-message-error` (domain error localized, or generic) |

## Discrepancies / backlog

- No `EditForm`/`DataAnnotationsValidator` — unlike the sibling create-forms in `/admin/shop/products/new` and `/admin/crm/new`, invalid input (e.g. non-numeric amount) just leaves the submit button disabled with no explanatory per-field message. A user can't tell *why* the button won't enable.
- Amount is entered and validated as raw kopecks-as-a-string (`Type="number"` with a help hint), rather than a UAH amount converted via `Money.FromUah` the way `/admin/shop/products/new`'s price field does — an inconsistent money-entry convention between two sibling admin forms.
