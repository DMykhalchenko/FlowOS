# OrderDetail — spec

| field | value |
|---|---|
| **Type** | `OrderDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/OrderDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Board** | [`ShopOrderIssued`](../../redesign/canvas/ShopOrderIssued.html) (handed over) and [`ShopOrderCancelled`](../../redesign/canvas/ShopOrderCancelled.html) (cancelled), ratified by the owner in PR #10960. An order still to hand over is [`ShopOrderFlow`](../ShopOrderFlow/spec.md), drawn by `canvas/Shop.html`, `canvas/ShopIssue.html`, `canvas/DeskShop.html` |
| **Status** | spec-done (#2621); sheet grammar applied (#6726); narrowed to a closed order, the cancel step moved to the shop panel (#10828 layer 4b); drawn as the record of the boards ShopOrderIssued / ShopOrderCancelled (#10828 layer 4g) |

## What it is

The read-only sheet of an order that is **already handed over or cancelled** — the «Видані» rows of the feed cell «Замовлення». An order still to hand over does not open this sheet: it opens [`ShopOrderFlow`](../ShopOrderFlow/spec.md), the panel of board DeskShop with «Написати · Скасувати · Видати» (and, for an unpaid «Видати», the sheet of board ShopIssue), the same component «Магазин» opens (#10828 layer 4b). `OrderFeedItem.IsOpen` decides: Confirmed and Pending are open (as «Магазин» counts them), Issued and Cancelled are not.

It is still a member of the **detail-sheet family** (§6b): it renders in `FlowMasterDetail`'s detail pane, **never opens a sheet of its own**, and its dock carries only the exit key — a closed order has nothing left to do, so no key is a lie. It is drawn by the boards ShopOrderIssued and ShopOrderCancelled: a record, below.

## Money

The hero total and each line item's amount render through `AdminMoneyDisplay.Format()` (e.g.
«1 500,50 ₴») — an order has no public twin, the operator-surface shape `AdminMoneyDisplay` exists
for, same as `DebtDetail`/`PaymentDetail`/`RentChargeDetail`/`CreditDetail` on this same feed cell.
**Not** `Money.ToDisplay()` (#5803).

## The record (boards ShopOrderIssued, ShopOrderCancelled; #10828 layer 4g)

- **Title «Замовлення»**, then one line «buyer · видано <when>» or «buyer · скасовано <when>». <when> is «сьогодні, 10:05», «вчора, 20:10», or the date and time for anything older, in the studio's time.
- **Rows with a hairline between them** (a line above the first one too):
  - one per line item, «Назва · N шт.» left and the line total right;
  - **«Оплата»**: how and when the order was paid, «картка · сьогодні, 10:04». The method is `PaymentRecordFormatter.Method` with its first letter lowered. It reads «не було» when no charge took money. While the payment cannot be read it stays empty, since «не було» would be a claim.
  - **«Видано»** with its time in the take colour, or **«Скасовано»** in rose.
- A cancelled record ends with the line «Якщо замовлення було оплачене, повернення — у «Оплати» (рядок «Потрібно повернути»)», because the refund of a paid cancelled order lives in «Оплати», not here.
- There is no badge, no hero total and no «Оформлено» fact: the boards draw none of them. Nothing is left to act on, so the dock carries the exit key only.
- Data:
  - when the order was issued or cancelled comes from `TenantOrderView.IssuedAt` / `CancelledAt` (`OrderDto`);
  - the payment comes from `IShopOrderCheckoutClient.GetSettlementAsync`: the newest charge that took the money, whatever happened to it afterwards.

## The cancel is not here any more

Cancelling an order (irreversible, touches money — D41-F6b) is a confirmation step of the shop panel, `ShopOrderPanel`'s `FlowConfirmStep`, with the same question, facts and consequences in words (the stock goes back; a payment that moved money is marked owed back; the client is not notified automatically). `OrderDetail` no longer has a dock key for it, a confirmation step, or a `CanCancel` parameter, and `OrderDetail.razor` is not in `Baselines/dock-danger-keys.txt`.
