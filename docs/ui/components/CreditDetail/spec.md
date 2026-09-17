# CreditDetail — spec

| field | value |
|---|---|
| **Type** | `CreditDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/CreditDetail.razor` (planned — #4904) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`EventDetail`](../EventDetail/spec.md) · [`PaymentDetail`](../PaymentDetail/spec.md) · [`DebtDetail`](../DebtDetail/spec.md) · [`RentChargeDetail`](../RentChargeDetail/spec.md) · **CreditDetail** |
| **Vocabulary** | FeedItem (expanded) — **credit** kind |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-first, not yet implemented (#4904, parent epic #4150) |

The **expanded view of one over-settled order** — the drill-in of a credit row in Стрічка's «Оплати» cell (`pages/me/feed`, teacher/host facet, no window — see feed spec → «Оплати», fourth kind).

FOCUS = **the amount collected twice** — not either individual settlement. What the sheet answers is "how much is owed back, and for what", not "which payment did this".

## Why this is not `PaymentDetail` or `DebtDetail`

A credit is **the inverse of a debt**: `Order.OutstandingKopecks(settlements) < 0` where a debt is `> 0`. Rendering it as a payment would fabricate a receipt for money that was, in net, never fully earned by a single settlement; rendering it as a debt would show a negative "amount owed" that reads as a bug rather than a fact. §6b's family law is that a row whose next-move question differs gets its own sheet — a debt asks "will this be paid", a credit asks "will this be given back" — so this is its own kind, not a flag on either sibling.

## What a credit row is

An **order whose settlements exceed what it required** — `OutstandingKopecks < 0`, computed by the same `SettlementLine` ledger `Order.OutstandingKopecks` already uses (ADR-0017/DEC-072). Sourced by `GetOverSettledOrdersQuery` (#3782), which had no caller until this task. The size of the credit is `-OutstandingKopecks`, never a separate stored field — a caller cannot forget the sign because there is nothing to disagree with the order's own arithmetic.

Credit rows are **merged into the same list** as payment/debt/rent-charge rows, above «зараз» (the same "one obligation, one place to look" argument #3478 established for debts) — but unlike every sibling kind in this cell, a credit row **carries no window**: see feed spec → «Оплати» for why.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Credit` | `CreditFeedItem` | — | **EditorRequired.** The full feed row (order id, subject, client display name, order description, amount due, settled, outstanding); no fetch. |
| `TenantId` | `Guid` | — | **EditorRequired.** The tenant the order belongs to. |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Закрити» key. |

## Content

- **Hero** — the client's display name as the ctx eyebrow; the **credit amount as the focus** (`AdminMoneyDisplay.Format()` of `-OutstandingKopecks`, e.g. «300,00 ₴», numeral face — **not** `Money.ToDisplay()`, #5803: this has no public twin, same operator-surface shape as `DebtDetail`); the order description as the sub-line.
- **Settlement breakdown** — «нараховано N ₴, отримано M ₴» (`AmountDueKopecks` vs `SettledKopecks`), so the sheet shows *how* the order came to be over-settled, not only that it is.
- **Manual-action note** — a plain-text line naming the studio's own options (return the difference, apply it to a future order, or keep it and record why) with no button behind any of them — see *Open* below for why.

## Dock

| State | The dock offers |
|---|---|
| every state | **«Закрити»** only |

No other dock key exists in this version. `SettleRefundCommand` — the only refund command the domain exposes — requires a `Payment` already in `PaymentStatus.RefundOwed`; an over-settled `Order` is not necessarily backed by any payment in that state (the excess can come from two independently-completed settlements, neither individually flagged for refund), so wiring «Повернути» here would either fabricate a precondition or offer a key that refuses — the named failure §6b forbids (*a key that is offered and then refuses is worse than one that was never offered*). Building the real next-move command is out of this task's scope (owner ruling, 2026-09-03).

## What this sheet deliberately does not offer

- **No «Повернути» / «Зарахувати» / «Лишити» keys.** See *Dock* above — none of the three next-moves the point alert's remark names has a domain command that applies generically to an over-settled order today.
- **No editing of the order or its settlements.** The credit is a fact of the ledger, not something this sheet corrects — correcting it is a domain change (a real refund/reallocation command), not a UI one.

## Open

- **The real next-move command.** `SettleRefundCommand` covers "refund a `RefundOwed` payment"; "refund/reallocate the excess on an over-settled `Order`" has no command yet. Whoever picks this up next needs a `domain:payments` decision on which of the alert's three moves to build first, and whether it operates on the `Order` or on one of its constituent `Payment` rows.
- **The alert relationship.** `OverSettledOrderHostAlertHandler` still fires per-event, independently of this cell; this sheet does not read or clear it. Whether the two should ever reconcile (e.g. an acknowledged credit suppressing a future point alert for the same order) is unasked here.
