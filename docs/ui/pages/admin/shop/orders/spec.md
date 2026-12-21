# Shop orders (`/admin/shop/orders`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/shop/orders` — **a redirect, not a screen**. The place-order form (`/admin/shop/orders/new`) is **unchanged** (page-canon §6: a create surface is a form). |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Admin/Shop/OrderListPage.razor` (a redirect: `OnInitialized` → `/me/feed?group=orders`) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — the surface is a **feed cell**, not a page |
| **Canon** | [`../../../me/feed/spec.md`](../../../me/feed/spec.md) → «Замовлення» · page-canon §6 |
| **Status** | **retired as a screen (#2520, epic #2473)** — the seventh surface folded. |

## The first destructive next-move

Every folded action so far was accept, edit, remove-from-queue or nothing. **Cancelling an order is not undoable**, so the mapping has to make it hard to do by accident and impossible to do meaninglessly:

- It lives in **the shop's own panel** (`ShopOrderPanel`, opened through `ShopOrderFlow`) as «Скасувати», a key that only opens a confirmation step (D41-F6a) — **never on the row**. A destructive action one careless tap away from a scroll gesture is a defect, not a convenience. `OrderDetail` is now the read-only sheet of an order that is already handed over or cancelled (#10828 layer 4b).
- It is offered **only where the domain allows it**: a **Confirmed** order. `Order.Cancel()` throws `shop.order_not_cancellable` for a Pending order and no-ops for a cancelled one.

### A defect the retired screen shipped

The screen hid its Cancel button **only for an already-cancelled order** — so it **offered Cancel on a Pending order**, where the domain refuses. That button could only ever produce an error. It was found by **driving the action live** during this fold (#2520); no unit test caught it, because the test would have asserted the page's own (wrong) rule. **The cell asks the domain, not the retired screen.**

## Where each capability went

| The retired screen could… | …and now |
|---|---|
| list orders (paged grid) | the **drum** — pending above «зараз», confirmed and cancelled below. Status places the row. |
| the **Inspector** (total · status · placed · line items · Cancel) | **`OrderDetail`**. It carries the **line items** — *the line items are the order*; a row that says only "Client · ₴900" hides what was actually bought. |
| **Cancel** | a **danger dock key**, only on a **Confirmed** order (see above). |
| **«Place order»** | a **group-level trigger** → `/admin/shop/orders/new` (the form). |

## Dropped, on purpose and on the record

- **Nothing** — and one defect **removed** (the impossible Cancel on a Pending order).
- **#2469:** this page was a **`FlowDataGrid`** consumer; the fold decrements that count toward its retirement.

## Discrepancies / backlog

- **A Pending order has no next-move at all** in the cell, because the domain gives it none: it is confirmed elsewhere (or by another flow), not from here. If confirming from this surface is wanted, that is a domain question (a `Confirm` command exists?) and its own issue — not something a fold PR invents.
- Anything else belongs in [`pages/me/feed/spec.md`](../../../me/feed/spec.md).
