# ShopOrderFlow — spec

| field | value |
|---|---|
| **Type** | `ShopOrderFlow` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/ShopOrderFlow.razor` (hosts `ShopOrderPanel` and `ShopIssueSheet`) |
| **Board** | `canvas/Shop.html`, `canvas/ShopIssue.html`, `canvas/DeskShop.html` — via [`board-index.md`](../../redesign/board-index.md) |
| **Decisions** | D30-S2 (a paid order is handed over at once), D30-S3 (an unpaid one opens the sheet where the money is taken first), D30-S4 («Скасувати замовлення»), D52-K1 (the panel's keys), D41-F6a/b (the cancel is a step) |
| **Status** | built in #10601 as page code of «Магазин»; extracted as one component in #10828 layer 4b |

## What it is

One **open order** of the shop — Confirmed or Pending, still to hand over — drawn by its boards. It has two entries and **one** body, so the two cannot draw it differently:

- «Магазин» (`/admin/shop/products`): a row opens the panel; the row's own «Видати» of an unpaid order opens the sheet directly (`StartWithIssue`).
- the feed cell «Замовлення» (`/me/feed?group=orders`): a row of an open order opens the same panel. The feed has no list of its own to number, so `Number = 0` and the title is just «Замовлення» (the page's `№ N` is the order's place in «Нові замовлення» and means nothing outside that list).

## Behaviour

- **The panel** (`ShopOrderPanel`): the buyer, what was ordered, the payment line, and the keys «Написати · Скасувати · Видати» (D52-K1). «Написати» only for a buyer with an account.
- **«Видати» of a paid order** hands it over at once and reports `OnDone`; of an unpaid one it opens `ShopIssueSheet` (lines, «Оплата · при видачі», «Як платить», «Отримати N ₴ і видати»).
- **Paid** is given by a host that already knows it («Магазин»); otherwise the flow asks `IShopOrderCheckoutClient.GetPaidOrderIdsAsync`. An answer that cannot be read is **neither**: guessing «not paid» would let «Отримати N ₴» take the money of an order that was already paid, so the flow shows the load error with a retry and offers no key.
- **«Скасувати»** only opens a confirmation step (`FlowConfirmStep`); the destructive key lives there. An order issued or cancelled elsewhere meanwhile (`shop.order_already_issued`, `shop.order_not_issuable`) is stale, not an error: the host is told and drops the row.
- `OnDone` means «this order is no longer open»: the host drops the row (the page) or reloads the cell (the feed).

An order already handed over or cancelled is not this component: it opens the read-only [`OrderDetail`](../OrderDetail/spec.md).
