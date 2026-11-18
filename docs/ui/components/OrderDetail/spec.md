# OrderDetail — spec

| field | value |
|---|---|
| **Type** | `OrderDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/OrderDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Board** | none for a closed order (`board-index.md`: нет доски). An order still to hand over is [`ShopOrderFlow`](../ShopOrderFlow/spec.md), drawn by `canvas/Shop.html`, `canvas/ShopIssue.html`, `canvas/DeskShop.html`; the old `mockup.html` was removed (#8174) |
| **Status** | spec-done (#2621); sheet grammar applied (#6726); narrowed to a closed order, the cancel step moved to the shop panel (#10828 layer 4b) |

## What it is

The read-only sheet of an order that is **already handed over or cancelled** — the «Видані» rows of the feed cell «Замовлення». An order still to hand over does not open this sheet: it opens [`ShopOrderFlow`](../ShopOrderFlow/spec.md), the panel of board DeskShop with «Написати · Скасувати · Видати» (and, for an unpaid «Видати», the sheet of board ShopIssue), the same component «Магазин» opens (#10828 layer 4b). `OrderFeedItem.IsOpen` decides: Confirmed and Pending are open (as «Магазин» counts them), Issued and Cancelled are not.

It is still a member of the **detail-sheet family** (§6b): it renders in `FlowMasterDetail`'s detail pane, **never opens a sheet of its own**, and its dock carries only the exit key — a closed order has nothing left to do, so no key is a lie. No board draws this sheet; the facts below are what it has always shown, and a board for it is the owner's to draw.

## Money

The hero total and each line item's amount render through `AdminMoneyDisplay.Format()` (e.g.
«1 500,50 ₴») — an order has no public twin, the operator-surface shape `AdminMoneyDisplay` exists
for, same as `DebtDetail`/`PaymentDetail`/`RentChargeDetail`/`CreditDetail` on this same feed cell.
**Not** `Money.ToDisplay()` (#5803).

## Sheet grammar (#6726)

Follows [The sheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721) as read for [Money sheets](../DetailSheet/spec.md#money-sheets--the-amount-stays-the-hero-6726): the order total stays the hero.

- **The state is ONE badge**, under the placed-at fact: the label the feed row already carries (`OrderStatus.*`, passed in as `StatusLabel`). Tone follows the raw order status — **wait** Pending · **ok** Confirmed · **term** Cancelled. The hero no longer has a sub-line: the state was all it said.
- **«Оформлено» is a labelled fact** — caption-tone label, «d MMMM, HH:mm» right-aligned. It replaces the clock-icon row that split the date and the time across two columns.
- **Line items are not facts.** «Назва ×N» left, the line total right, no icon and no caption label — the name is its own label (grammar rule 2 would uppercase a product name). They sit under the badge row.
- The dock carries the exit key only.
- **Alignment.** Fact rows align their label and value on the text **baseline** (a label is 11px, a value 14px — centring them would float the smaller one). A line item's amount hugs the right edge and lets the product name take the remaining width, so a long name wraps instead of squeezing the amount.

## The cancel is not here any more

Cancelling an order (irreversible, touches money — D41-F6b) is a confirmation step of the shop panel, `ShopOrderPanel`'s `FlowConfirmStep`, with the same question, facts and consequences in words (the stock goes back; a payment that moved money is marked owed back; the client is not notified automatically). `OrderDetail` no longer has a dock key for it, a confirmation step, or a `CanCancel` parameter, and `OrderDetail.razor` is not in `Baselines/dock-danger-keys.txt`.
