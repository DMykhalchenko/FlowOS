# Shop products (`/admin/shop/products`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/shop/products` — **a redirect, not a screen**. The product forms (`/admin/shop/products/new`, `/admin/shop/products/{ProductId:guid}/edit`) are **unchanged** — a create/edit surface is a form, and a form is not folded (page-canon §6). |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Shop/ProductListPage.razor` (a redirect: `OnInitialized` → `/settings?active=shop`) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — the product **catalogue** is the «Магазин» **settings category** (`ShopSettingsBody`), not a page |
| **Canon** | [`../../../settings/spec.md`](../../../settings/spec.md) → «Магазин» (id `shop`) · [`../../../../components/ShopSettingsBody/spec.md`](../../../../components/ShopSettingsBody/spec.md) · page-canon §5a · §6 rule C |
| **Status** | **catalogue re-homed to settings «Магазин» (#6956, epic #6941)** — reverses the #2512 feed-cell fold. The route stays a redirect; only its target changed. |

## What this route is

**Nothing renders here.** `/admin/shop/products` redirects to the **«Магазин» category** of settings
(`/settings?active=shop`).

## History: feed cell (#2512) → settings catalogue (#6956)

#2512 folded this screen into a **«Товари» feed cell** when the `/admin/*` exception was abolished.
Epic #6941 refined the principle (§6 rule C): **a catalogue of what a role OFFERS belongs in settings;
an event/record belongs in the feed.** A product catalogue is an offering, not a stream of events, so
#6956 moved it from the feed into the «Магазин» settings category. Shop **orders** (events) stayed a
feed cell («Замовлення», `OrdersFeedSource`).

The no-time-row insight #2512 produced still stands and is still used elsewhere — `IFeedItem.HasTime`
(default `true`) remains the row law for any timeless feed item; `ProductFeedItem` was its first user and
is retired with the cell, but the law it taught is kept (component-canon → *FlowFeedItem*).

## Where each capability lives now

| Capability | Where |
|---|---|
| list products | the «Магазин» settings body (`ShopSettingsBody`) — inline flat line-rows, ordered attention-then-alphabetical |
| name · price · stock · availability | the settings row (title = name; detail = `price ₴ · availability`) |
| **Edit** | the row's chevron → `/admin/shop/products/{id}/edit` (form, unchanged) |
| **«New product»** | the «+ Новий товар» action-row → `/admin/shop/products/new` (form, unchanged) |
| Pro-gate | moved from the feed's `FeedGroupPolicy.ProGatedIds` to the settings tree visibility (Host + Pro); locked-but-visible when not on Pro |

## Discrepancies / backlog

- The product **image** (`ProductDto.ImageRef`) is not shown on the row: the settings ring has no avatar
  slot, and the retired feed row did not show it either, so nothing regressed. Recorded, not silently
  dropped.
- Anything else about the catalogue surface belongs in [`../../../../components/ShopSettingsBody/spec.md`](../../../../components/ShopSettingsBody/spec.md).
