# OrderDetail — spec

| field | value |
|---|---|
| **Type** | `OrderDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/OrderDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Status** | spec-done (#2621) |

## What it is

A member of the **detail-sheet family**: the drill-in of one feed-item kind (§6b — one detail per kind). It renders in `FlowMasterDetail`'s detail pane, carries its actions on the **dock**, and **never opens a sheet of its own**.

**Its behaviour is specified by the family, not restated here.** See [the family spec](../DetailSheet/spec.md) for the law (no nested sheets · actions on the dock · a destructive key is Danger, confirmed, and does not wear the dismissal's glyph · the keys are the aggregate's rules, not the retired screen's habits) and for this sheet's own row in the members table — what it opens from, which dock keys it shows, and which domain guard each key respects.

Restating it here is exactly what this spec refuses to do: eleven copies of one law drift apart at the first change to it.

## Money

The hero total and each line item's amount render through `AdminMoneyDisplay.Format()` (e.g.
«1 500,50 ₴») — an order has no public twin, the operator-surface shape `AdminMoneyDisplay` exists
for, same as `DebtDetail`/`PaymentDetail`/`RentChargeDetail`/`CreditDetail` on this same feed cell.
**Not** `Money.ToDisplay()` (#5803).
