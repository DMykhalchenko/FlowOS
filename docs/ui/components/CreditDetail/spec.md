# CreditDetail — spec

| field | value |
|---|---|
| **Type** | `CreditDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/CreditDetail.razor` (planned — #4904) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`EventDetail`](../EventDetail/spec.md) · [`PaymentDetail`](../PaymentDetail/spec.md) · [`DebtDetail`](../DebtDetail/spec.md) · [`RentChargeDetail`](../RentChargeDetail/spec.md) · **CreditDetail** |
| **Vocabulary** | FeedItem (expanded) — **credit** kind |
| **Board** | `canvas/Payments.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done — read-only shipped (#4904); «Записати повернення» next-move added (#5883, parent epic #4150) |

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
| `OnClose` | `EventCallback` | no-op | Raised when the sheet is dismissed — the dock's «Назад» (a drill-in, §6b), swipe-down or a scrim tap (component-canon §4d). |
| `OnRefunded` | `EventCallback` | no-op | **(#5883)** Raised after a **successful** «Записати повернення»; the feed drops the credit row (the order no longer reads over-settled) and clears its selection. |

## Content

- **Hero** — the client's display name as the ctx eyebrow; the **credit amount as the focus** (`AdminMoneyDisplay.Format()` of `-OutstandingKopecks`, e.g. «300,00 ₴», numeral face — **not** `Money.ToDisplay()`, #5803: this has no public twin, same operator-surface shape as `DebtDetail`); the order description as the sub-line.
- **Settlement breakdown** — two labelled facts, **Нараховано** `AmountDueKopecks` and **Отримано** `SettledKopecks` (#6726, *Sheet grammar* below), so the sheet shows *how* the order came to be over-settled, not only that it is.
- **Next-move note** — a plain-text line: if the difference has already been returned to the client (cash at the studio, a transfer), record it with the key below; applying it to a future order, or keeping it and recording why, are named as options with no button.
- **Error** — a localized domain error under the note (`flow-inline-message-error`) when the record is refused.

## Sheet grammar (#6726)

Follows [The sheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721) as read for [Money sheets](../DetailSheet/spec.md#money-sheets--the-amount-stays-the-hero-6726): the credit amount stays the hero.

- **The breakdown is two labelled facts**, not one sentence — **Нараховано** and **Отримано**, each with its amount at the right. The old single line «Нараховано N / отримано M» had no value column to align to.
- **The state is ONE badge**, «Переплата» (`State.Credit.Overpayment`), **wait** tone — an overpayment is money owed back and not yet recorded as returned — under the last fact row, above the next-move note.
- The next-move note and the error are prose, unchanged.

## Dock

| State | The dock offers |
|---|---|
| idle | «Назад» + **«Записати повернення»** (`check`, primary) |
| recording in flight | «Назад» + «Записати повернення» **disabled** |
| record refused | «Назад» + «Записати повернення» **re-enabled**; the localized error shows in the sheet, the row stays |
| record succeeded | — the sheet closes (`OnRefunded`) and the credit leaves the feed |

**What «Записати повернення» is (#5883).** It records that the host **already returned** the excess to the payer away from FlowOS — cash at the studio, a transfer from the studio's own account. `RecordRefundCommand` writes a `SettlementKind.Refund` row against the **order**, born `Completed`, attested by the signed-in host (`RefundSourceKind = ManualReconciliation`, `RefundActorId`), with **no provider call**. The ledger then reads outstanding 0 and the order stops being over-settled. The amount is always the **whole** credit (`-OutstandingKopecks`): the handler refuses any amount above it, and refuses an order that is no longer over-settled, so a second press can never record the money twice.

It operates on the order and not on a payment because an over-settled order is not backed by a `RefundOwed` payment (the excess is two independently completed settlements), so `SettleRefundCommand` — which requires `RefundOwed` — has nothing to act on. The refund row names the newest completed charge that can still cover the amount (`RefundOfPaymentId`); the charge itself is never mutated (DEC-069-A ruling #1).

**Why a recording and not a provider refund.** Monobank aggregates every acquiring payment into one lump-sum payout and gives the studio no per-payment information, so FlowOS's ledger is the only per-payment record there is: a refund made outside FlowOS must be recorded here or it exists nowhere. A refund *through* the provider on an over-settled order is a different case — before the payout it reduces the payout, after it it comes out of money already received, and it cannot be assumed to land the same day — and is deliberately not offered here (see *Open*).

## What this sheet deliberately does not offer

- **No provider refund.** See above and *Open*.
- **No partial amount.** The key records the whole credit; the handler nevertheless accepts and validates a smaller amount, so a later slice can add an input without a domain change.
- **No «Зарахувати» / «Лишити» keys.** Neither next-move has a domain command that applies generically to an over-settled order today.
- **No editing of the order or its settlements.** The credit is a fact of the ledger, not something this sheet corrects.

## Open

- **A provider refund of an over-settled order.** Needs a decision on the Monobank payout timing above (before the payout / after it), what the host sees in each, and that a refund is not matched to one payment the same day. `SettleRefundCommand` still covers only a `RefundOwed` payment.
- **Applying the credit to a future order / keeping it with a reason** have no command yet.
- **The alert relationship.** `OverSettledOrderHostAlertHandler` still fires per-event, independently of this cell; this sheet does not read or clear it. Whether the two should ever reconcile (e.g. an acknowledged credit suppressing a future point alert for the same order) is unasked here.

## Owning studio (#6748, follows #6743)

Where the list spans studios — a teacher's «Оплати» (#6293) — a credit row says whose it is, exactly as a payment row does (see [PaymentDetail → Owning studio](../PaymentDetail/spec.md#owning-studio-6743-owner-review-2026-10-01)): the studio follows the amount on the row's detail line («200,00 ₴ · Сакура»), and this sheet gets a labelled fact row **«Студія»** (label left, name at the right edge) **first** in its rows. Source: `OverSettledOrderDto.TenantId`, set only by the payee-scoped query; `TeacherPaymentClient` resolves the name once per distinct tenant → `HostCreditView.StudioName`. The tenant-scoped reads leave it null and nothing is drawn — the studio there is constant. A tenant that cannot be named is null, never a GUID.

