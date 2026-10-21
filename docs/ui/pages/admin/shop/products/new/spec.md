# Create product (`/admin/shop/products/new`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/shop/products/new` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Shop/CreateProductPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin (create-form) |
| **Board** | `canvas/Shop.html` — via [`board-index.md`](../../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | page-canon §8 (Admin archetype) — no dedicated TRC for Shop |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Add a new catalogue product — photo, name, category, price (UAH), stock count — reached from `/admin/shop/products`'s "New product" action. The same page in edit mode (`/admin/shop/products/{id}/edit`) prefills these and adds a discontinue danger key.

## Component inventory

`FlowCreatePanel` (title + parent back-link to `/admin/shop/products`; Save + edit-mode discontinue on its bottom action-dock, #2065) · `FlowUpload` + photo preview (#2857) · `EditForm`+`DataAnnotationsValidator` · `FlowLineField` × 4 (§4a flat line-fields, #2197 — replaced the earlier boxed `FlowField`/`FlowInput`) · per-field inline `ValidationMessage` · `FlowSegmented` (availability). No inline submit button — Save lives on the dock.

## Behaviour

**Photo (#2857).** An optional product image leads the form (a product's image is its most recognizable attribute), mirroring the hall form's photo block and using the same canon `FlowUpload` control (default accept = the server's image allowlist, so the picker cannot offer what the server rejects). Picking a file buffers its bytes and shows an inline preview; the upload itself happens on Save — for a create, after `CreateProductAsync` returns the new product's id, the buffered bytes go to `SetProductImageAsync` (upload via `MediaUploadService`, tenant-scoped, then `SetProductImageCommand`); edit mode prefills the preview from the product's existing `ImageRef` (served at `/media/{ref}`) and replaces it if a new file is picked. The whole image backend — `Product.Image`/`SetImage` (ADR-0011 `MediaRef`), `SetProductImageCommand`/`Handler`, `ProductDto.ImageRef`, and the `POST /admin/shop/products/{id}/image` endpoint — already existed and was unit-tested; #2857 only added the UI door that reaches it (it was unreachable before).

Proper client-side validation: `[Required]`/`[MaxLength]` data annotations drive inline `ValidationMessage`s per field before Save is attempted. Price is entered in UAH and converted to kopecks via `Money.FromUah` on submit. On success, navigates back to the list; no inline success confirmation is shown (the list itself is the confirmation).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| not-Pro (#3181) | Shop is a Pro capability — a non-Pro studio is **redirected to `/me/feed`** on load and the form never renders (the endpoint filter is the real security boundary; this shuts the route door too). Three doors, all shut: `ProEntitlementEndpointFilter` on `/products`/`/orders` is the security boundary, this redirect shuts the URL door, and #3183's shipped feed replaces «Товари»/«Замовлення» with the «Розблокувати Pro» cell, so there is no nav path to the form either — #3183 chose the feed-cell upgrade affordance, not a per-page paywall interstitial (#4614). |
| forbidden | Dedicated `flow-state-panel` (no tenant resolved) |
| validation failure | ✅ Per-field inline errors via `DataAnnotationsValidator`/`ValidationMessage` — the reference-quality example in this facet |
| mutation success | Full navigation back to `/admin/shop/products` — no toast/inline confirmation on this page itself |
| mutation failure | Inline `flow-inline-message-error` (domain error localized, or generic) |

## Discrepancies / backlog

- **No explicit "remove photo" affordance yet (#2857).** A picked photo can be *replaced* (pick another), but there is no clear-to-none control in edit mode, even though the `DELETE /admin/shop/products/{id}/image` (`ClearProductImageHandler`) endpoint exists. Deliberately out of this pass's scope — add when the need is real.
- No inline success confirmation before navigating away — page-canon §8 allows either an inline confirm or a toast, but this page does neither; the user's only feedback is landing back on the (now-updated) list.
- This is the one form in the Payments/Shop group with *correct* per-field validation — contrast with `/admin/payments/checkout` and `/admin/shop/orders/new`, which gate submission via a computed boolean with no per-field messages. Worth using this page as the canon reference when fixing the other two.
