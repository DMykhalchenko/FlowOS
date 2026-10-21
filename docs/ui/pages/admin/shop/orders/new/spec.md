# Place order (`/admin/shop/orders/new`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/shop/orders/new` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Shop/PlaceOrderPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin (create-form) |
| **Board** | `canvas/ShopIssue.html` — via [`board-index.md`](../../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | page-canon §8 (Admin archetype) — no dedicated TRC for Shop |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Place a shop order on a client's behalf — pick a client, add products one at a time (each becomes an editable line item with quantity), submit. Reached from `/admin/shop/orders`'s "Place order" action.

## Component inventory

`FlowClientPicker` · dynamic line-item rows (`FlowInput` quantity + remove `FlowButton` per row) · `FlowProductPicker` (add-product search) · `FlowButton` (submit) — **no `FlowForm`/`EditForm` validation wrapper**, same gap as `/admin/payments/checkout`.

**#6272 (epic #6263) — `FlowCreatePanel.Subtitle` = «Вручну».** Component-canon §4b rung 3: the feed's
«Оформити замовлення» row used to carry a Detail line, «Оформити замовлення вручну» — a tautology on
the title save for the one new fact, «вручну» (manual entry, as opposed to a client's own storefront
checkout). That one word moves to this form's own head as its Subtitle; the row's title is unchanged.

## Behaviour

Adding an already-present product increments its quantity instead of duplicating the row. Submit is gated by a computed `CanSubmit` (client selected + at least one line item + every quantity parses as a positive int). On success, navigates back to `/admin/shop/orders`.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| not-Pro (#3181) | Shop is a Pro capability — a non-Pro studio is **redirected to `/me/feed`** on load and the form never renders (the endpoint filter is the real security boundary; this shuts the route door too). Three doors, all shut: `ProEntitlementEndpointFilter` on `/products`/`/orders` is the security boundary, this redirect shuts the URL door, and #3183's shipped feed replaces «Товари»/«Замовлення» with the «Розблокувати Pro» cell, so there is no nav path to the form either — #3183 chose the feed-cell upgrade affordance, not a per-page paywall interstitial (#4614). |
| forbidden | Dedicated `flow-state-panel` (no tenant resolved) |
| empty line items | `FlowField`/line-item list only renders once at least one product has been added — no placeholder copy for the "nothing added yet" moment |
| validation failure | **Gap** — same as checkout: submit just stays disabled, no per-field/per-row inline errors |
| mutation success | Full navigation back to `/admin/shop/orders` — no inline confirmation |
| mutation failure | Inline `flow-inline-message-error` |

## Discrepancies / backlog

- Same missing-per-field-validation gap as `/admin/payments/checkout` — contrast with `/admin/shop/products/new`'s `DataAnnotationsValidator` pattern, which should be the target to converge on.
- No empty-state copy before any product is added (the line-items `FlowField` simply doesn't render) — a first-time user sees only the client picker and product picker with no cue that line items will appear once a product is added.
