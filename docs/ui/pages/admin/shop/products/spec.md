# «Магазин» (`/admin/shop/products`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/shop/products` — a **screen** (owner 04.11, reverses #6956: the catalogue is no longer a settings category). The product forms `/admin/shop/products/new`, `/{id}/edit` stay forms. |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Shop/ProductListPage.razor` |
| **Boards** | [`Shop`](../../../../redesign/canvas/Shop.html), [`ShopIssue`](../../../../redesign/canvas/ShopIssue.html) (phone), [`DeskShop`](../../../../redesign/canvas/DeskShop.html) (1440), [`ShopLimit`](../../../../redesign/canvas/ShopLimit.html) (the limit without Pro, D52-X66d) — `docs/ui/redesign/board-index.md` → `/admin/shop/products` |
| **Auth** | `StudioStaff`; Pro-gated (a locked line with «Порівняти плани» when the space is not on Pro) |
| **Status** | phone screen built (#10600). 1440 right panel and the sheet of an **unpaid** «Видати» — #10601 (needs #7514). |

## What it shows

One screen: the space link (its logo, or its initials when there is none, D52-P7, #13789), the title «Магазин», then

1. **«Нові замовлення · N»** — orders still to hand over (status Confirmed / Pending), oldest first. A row: number, buyer, what was bought, the pay line («оплачено · N ₴» in the take colour / «оплата при видачі · N ₴»), key **«Видати»**.
2. **«Товари» · «+ Додати»** — the whole catalogue (low stock first, then by name). A row: image or a placeholder, name, under it what is on the shelf, price. The line under the name: «немає в наявності» for a good taken off sale or with none left; red «залишилось N» when low (`ProductDto.IsLowStock`, from the product's low-stock threshold, #7334); else «є в наявності» below 1024 px (board SwipeShop) and «N в наявності» from 1024 px (board DeskShop). The board's «без обмеження» has no data behind it yet. A row opens the edit form.

### Without Pro (D52-X66, behind `Release.Platform.ProLimits`)

With the flag on the page is open to every space (no locked line). The header of «Товари» carries «N з 3 · без Pro» beside «+ Додати»; at the limit «+ Додати» is gone and one amber card follows the list: «Без Pro — до 3 товарів», what a fourth needs, «Спробувати Pro безкоштовно» and «Тариф ›» (both lead to «Тариф»; only «Спробувати Pro» there starts the trial). Only products on sale count; nothing already on sale is hidden or taken down, and the public shelf keeps showing them. A new product, or one put back on sale, past the limit is refused with `platform.quota_exceeded.shop_products`. A space on Pro or a trial sees no counter and no card.


- A **paid** order is handed over at once (D30-S2): `IShopAdminClient.IssueOrderAsync` → `Order.Issue`; the row leaves the list. A repeat or a cancelled order is refused by the domain; the page then just drops the stale row.
- An **unpaid** order shows its pay line and **no key** until #10601 / #7514 («Отримати N ₴ і видати», settle then issue). A key that does nothing is a lie.
- «Paid» is FOUND in Payments, never inferred: `IShopOrderCheckoutClient.GetPaidOrderIdsAsync` returns an order only when a Payments order exists for it and nothing is outstanding on it (90-day look-back). An order with no Payments order yet (the outbox has not delivered `OrderPlaced`) or outside the look-back is unknown — no key, the «оплата при видачі» line.

## Entry points

The rail «Магазин» (`SpaceSectionNav`) and the menu block «Вміст» (`LauncherSheet`) lead here. The old `/settings?active=shop` category and the feed cell «Замовлення» remain until the settings of the shop (enable, payment, pickup) are re-homed.
