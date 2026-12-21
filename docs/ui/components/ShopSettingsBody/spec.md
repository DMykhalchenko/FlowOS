# ShopSettingsBody — spec

| field | value |
|---|---|
| **Type** | `ShopSettingsBody` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/Settings/ShopSettingsBody.razor` |
| **Status** | **live (#6956, epic #6941)** — the shop product **catalogue** moves out of the feed («Товари» cell, #2512) into the «Магазин» category of «Простір» settings. |
| **Canon** | `docs/ui/pages/settings/spec.md` (the «Магазин» row, id `shop`) · page-canon §5a (settings row-law) · §6 rule C (a catalogue of what a role OFFERS lives in settings; an event/record lives in the feed) · component-canon §6a (flat line-row law) |

The settings category «Магазин» (`?active=shop`, Space section, **Host + Pro**). The product **forms**
(`/admin/shop/products/new`, `/admin/shop/products/{ProductId:guid}/edit`) are **unchanged** — a
create/edit surface is a form, and a form is not folded into settings (page-canon §6). Shop **orders**
stay a feed cell (`OrdersFeedSource`, «Замовлення») — an order is an event, not a catalogue row.

## The catalog settings-body pattern (#6956 establishes it)

«Магазин» is the first of four catalogs migrating out of the feed into settings (the others —
«Абонементи» #6955, «Плани навчання» / «Сторінки» #6954 — follow this same pattern). A *catalog* body
is distinct from a *link-out* body (Rooms/Facilitators, a single `AssistRow`): the catalogue **list
itself renders inline** in the ring, while the per-item **editor stays a route**.

Owner-ratified shape (2026-10-06, Option A — inline flat line-rows):

- A **«+ Новий товар»** action-row at the top → navigates to the `/admin/shop/products/new` form.
- One **flat line-row per product**, ordered by **attention then alphabetical** (withdrawn / out-of-stock
  first — the operator acts on those; healthy stock after), each row:
  - **Title**: product name.
  - **Detail**: `price ₴ · availability` — availability reads as one of *«N в наявності»* / *«немає в
    наявності»* (in catalogue but zero stock) / *«приховано»* (withdrawn). Out-of-stock and withdrawn
    read differently because an operator acts differently on each (carried from the retired «Товари»
    row, #2512).
  - **Chevron** → the product's `/admin/shop/products/{id}/edit` form (the row's own next-move; the
    retired feed cell's Inspector was a read-only restatement of the row + Edit, and both survive).
- **No product image on the row.** `ProductDto.ImageRef` is not shown — the settings ring has no avatar
  slot, and the retired feed row did not show it either (recorded discrepancy, products cell spec).
  Nothing regresses.

This stays within §5a: the body carries **no dock** and nothing is batch-submitted. The «+ Новий товар»
row and each product row are navigations, not inline-saved fields — a catalog body **reads** the
offering and **routes** to the form to change it, which is the §5a line-row law applied to a list whose
editing lives behind a route (component-canon §6a: a roster whose rows carry route-bound editing is a
link to that route, not an inline editor).

## States

| State | Render |
|---|---|
| **Pro-locked** (tenant not on a Pro plan) | the category is **visible but locked**: a lock-icon row + «Магазин доступний у тарифі Pro» + a CTA linking to `/admin/settings/billing/plans`. No product list, no «+ Новий товар». Visibility is Host + Pro — see Behaviour. |
| **Empty** (Pro, zero products) | the «+ Новий товар» row + an empty-state line «Ще немає товарів» — the one action is to add the first product. |
| **Loaded** | «+ Новий товар» row + the product line-rows. |
| **Loading** | skeleton line-rows matching the row dimensions (150ms show-delay; §5a). |
| **Error** | an error line with retry — never a raw status string. |

## Behaviour

- **Visibility gate.** «Магазин» appears in the Space section only for a Host whose tenant is on a Pro
  plan, OR locked-but-visible when not (so the capability is discoverable and the upsell has a home).
  The Pro-gate that previously lived in the feed's `FeedGroupPolicy.ProGatedIds` moves here, to the
  settings tree's visibility (`SettingsTree.IsVisible`). Orders keep their own feed Pro-gate.
- **Deep link.** `?active=shop` opens this category. The retired `/admin/shop/products` **list** route
  now redirects to `/settings?active=shop` (was `/me/feed?group=products`, #2512 — reversed). The
  `/admin/shop/products/new` and `/{id}/edit` form routes are untouched.
- **Back/cancel from the forms** returns to `?active=shop` (was `?group=products`).

## Traceability

Reverses the shop half of #2473/#2512 (the «Товари» feed-cell fold). Implements the «Магазин» row of
the unified settings tree (#6942). `shop` id and placement: `docs/ui/pages/settings/spec.md`.
