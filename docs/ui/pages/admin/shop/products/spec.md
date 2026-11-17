# «Магазин» (`/admin/shop/products`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/shop/products` — a **screen** (owner 04.11, reverses #6956: the catalogue is no longer a settings category). The product forms `/admin/shop/products/new`, `/{id}/edit` stay forms. |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Shop/ProductListPage.razor` |
| **Boards** | [`Shop`](../../../../redesign/canvas/Shop.html), [`ShopIssue`](../../../../redesign/canvas/ShopIssue.html) (phone), [`DeskShop`](../../../../redesign/canvas/DeskShop.html) (1440) — `docs/ui/redesign/board-index.md` → `/admin/shop/products` |
| **Auth** | `StudioStaff`; Pro-gated (a locked line with «Порівняти плани» when the space is not on Pro) |
| **Status** | phone screen built (#10600). 1440 right panel and the sheet of an **unpaid** «Видати» — #10601 (needs #7514). |

## What it shows

One screen: the space link, the title «Магазин», then

1. **«Нові замовлення · N»** — orders still to hand over (status Confirmed / Pending), oldest first. A row: number, buyer, what was bought, the pay line («оплачено · N ₴» in the take colour / «оплата при видачі · N ₴»), key **«Видати»**.
2. **«Товари» · «+ Додати»** — the whole catalogue (low stock first, then by name). A row: image or a placeholder, name, red «залишилось N» (`ProductDto.IsLowStock`, from the product's low-stock threshold, #7334), price. A row opens the edit form.

## «Видати»

- A **paid** order is handed over at once (D30-S2): `IShopAdminClient.IssueOrderAsync` → `Order.Issue`; the row leaves the list. A repeat or a cancelled order is refused by the domain; the page then just drops the stale row.
- An **unpaid** order shows its pay line and **no key** until #10601 / #7514 («Отримати N ₴ і видати», settle then issue). A key that does nothing is a lie.
- «Paid» is FOUND in Payments, never inferred: `IShopOrderCheckoutClient.GetPaidOrderIdsAsync` returns an order only when a Payments order exists for it and nothing is outstanding on it (90-day look-back). An order with no Payments order yet (the outbox has not delivered `OrderPlaced`) or outside the look-back is unknown — no key, the «оплата при видачі» line.

## Entry points

The rail «Магазин» (`SpaceSectionNav`) and the menu block «Вміст» (`LauncherSheet`) lead here. The old `/settings?active=shop` category and the feed cell «Замовлення» remain until the settings of the shop (enable, payment, pickup) are re-homed.
