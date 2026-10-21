# OrderDetail — spec

| field | value |
|---|---|
| **Type** | `OrderDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/OrderDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Board** | `canvas/Shop.html`, `canvas/ShopIssue.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done (#2621); sheet grammar applied (#6726) |

## What it is

A member of the **detail-sheet family**: the drill-in of one feed-item kind (§6b — one detail per kind). It renders in `FlowMasterDetail`'s detail pane, carries its actions on the **dock**, and **never opens a sheet of its own**.

**Its behaviour is specified by the family, not restated here.** See [the family spec](../DetailSheet/spec.md) for the law (no nested sheets · actions on the dock · a destructive key is Danger, confirmed, and does not wear the dismissal's glyph · the keys are the aggregate's rules, not the retired screen's habits) and for this sheet's own row in the members table — what it opens from, which dock keys it shows, and which domain guard each key respects.

Restating it here is exactly what this spec refuses to do: eleven copies of one law drift apart at the first change to it.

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
- The dock («Скасувати», only while cancellable) is an ordinary key with `Role = confirm-opener`: it no longer cancels, it opens the confirmation step (below).
- **Alignment.** Fact rows align their label and value on the text **baseline** (a label is 11px, a value 14px — centring them would float the smaller one). A line item's amount hugs the right edge and lets the product name take the remaining width, so a long name wraps instead of squeezing the amount.

## The cancel is a step (#7747, D41-F6a / D41-F6b)

Cancelling an order is **irreversible** (the Shop module has no operation that returns a cancelled order to Confirmed — `Order.Status` is written only at creation and by `Cancel`) and **touches money**, so D41-F6b requires a **step**, not a toast, and it must not run on the first press.

The dock key «Скасувати» (`Role = confirm-opener`, an ordinary key) replaces the body with [`FlowConfirmStep`](../FlowConfirmStep/spec.md):

- **Question** «Скасувати замовлення?»; **what**: the client and the total (the hero's own amount, `AdminMoneyDisplay`).
- **Consequences in words, and only what the code does** (read from `CancelOrderHandler` and `PaymentRefundOwedOnShopOrderCancellationHandler`): the order is cancelled for good; the stock of every line goes back; **a payment that actually moved money (a charge or cash) is marked owed back to the client**, while an order nothing settled simply stops being owed; **the client is not notified automatically** — nothing consumes `OrderCancelled` for a message.
- **No required step**: the handler takes no reason, so none is asked for. The focus therefore enters on «Назад», never on the destructive key (FlowConfirmStep spec → Focus). The destructive key says **«Скасувати замовлення»**.
- After success the sheet closes and «Замовлення скасовано» is announced politely; after a refusal (an order that is no longer Confirmed, a network error) the step stays, the error is a `role="alert"` on it and the focus stays on the destructive key.
- `DockKeyKind.Danger` leaves this file: `OrderDetail.razor` is removed from `Baselines/dock-danger-keys.txt` in the same change (the ratchet falls from 18 uses in 12 files by one place).
