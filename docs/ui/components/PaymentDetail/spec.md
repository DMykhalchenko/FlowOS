# PaymentDetail — spec

| field | value |
|---|---|
| **Type** | `PaymentDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/PaymentDetail.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`EventDetail`](../EventDetail/spec.md) · [`StudentDetail`](../StudentDetail/spec.md) · [`SpaceDetail`](../SpaceDetail/spec.md) · **PaymentDetail** |
| **Vocabulary** | FeedItem (expanded) — payment kind |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — shipped (#2434, the third and final slice of #2416; canon written #2441) |

The **expanded view of one pending client payment** — the drill-in of Стрічка's «Оплати» cell (`pages/me/feed`, teacher/host facet). Before #2434 the row opened a bespoke `.pay-*` Accept dialog directly; folding it onto the standard row law made acceptance a **dock action on an item-open sheet**, with the payment-method choice as the sheet's own body input.

FOCUS = **the amount** — it is what the accept decision is about; the client and what the payment is for are the context around it.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Payment` | `PaymentFeedItem` | — | **EditorRequired.** The full feed row; no fetch. |
| `TenantId` | `Guid` | — | **EditorRequired.** The tenant the payment belongs to; the feed resolves it from the signed-in practitioner's claims. |
| `OnAccepted` | `EventCallback` | no-op | Raised after a **successful** accept; the feed drops the payment (it is no longer pending) and clears its selection. |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Назад» key. |

Actions are **not** parameters — they morph the nav-dock via `ShellDockState`. The accept call (`IHostPaymentClient.AcceptAsync`) lives in this component, which owns the method/busy/error state its dock key reads.

## Content

- **Hero** — the client's display name as the ctx eyebrow (falls back to a generic label when the payment carries none); the **amount as the focus** (`Money.ToDisplay()`, numeral face — never raw kopecks); the payment description as the sub-line.
- **Method rows** — the three payment methods (готівка · термінал · онлайн), a real `role="radiogroup"` with `aria-checked` (the retired dialog used plain buttons with neither). This is the accept's **input**, which is why it sits in the body: the dock key waits on it rather than a second sheet opening to ask.
- **Error** — a localized domain error under the methods (`flow-inline-message-error`) when an accept is refused.

## Two states, because the cell now carries two halves (#2479)

«Оплати» is a **window** on the «зараз» axis, not a pending-only list: pending payments above, **settled history below**. So this sheet has two shapes, and which one it takes is decided by the payment's status — never by a parameter the caller passes:

| The payment is… | The sheet shows | The dock offers |
|---|---|---|
| **pending** | amount hero + the three payment-method rows (the accept's input) | «Назад» + **«Прийняти»** (primary, gated on a method being chosen) |
| **settled** (accepted · failed · refunded · **refund-owed**) | amount hero + a **record** of what happened (accepted-on / refunded-on / **refund-owed-on** line-rows) — no method chooser, because there is nothing to accept | **«Назад» only** |

A key that acts on state which no longer applies is exactly what the family law forbids (component-canon §6b) — the same reason `StudentDetail` drops «Привітати» once a student is greeted.

## States

There is no loading or error *load* state — the item is fully known from the feed row (family law, §6b).

| State | Dock |
|---|---|
| No method chosen yet | «Назад» + «Прийняти» (`check`, primary) **disabled** |
| Method chosen | «Назад» + **«Прийняти»** enabled |
| Accept in flight | «Назад» + «Прийняти» disabled |
| Accept refused | «Назад» + «Прийняти» **re-enabled**; the localized error shows in the sheet, the row stays in the drum |
| Accept succeeded | — the sheet closes and the payment leaves the feed in place |

## Behaviour notes

- **Refund is not here, by design.** The group's source (`GetPendingPaymentsForHost`) filters to `PaymentStatus.Pending`, so a row is never an accepted/completed payment and Refund — which needs one — can never apply. The retired `PaymentsPage`'s Refund sheet was unreachable dead code for the same reason and was not carried over (#2326).
- **`RefundOwed` is a read-only record, not an action (DEC-069, #3415).** Cancelling a booking whose payment was `Completed`/`Accepted` transitions it to `RefundOwed` (`Payment.MarkRefundOwed`); this sheet only shows *when* the obligation was recorded («Потрібно повернути» + refund-owed-on line-row), the same shape as the refunded-on row. There is no in-sheet settle action — provider-side refund is out of scope here and tracked separately (#3419).
- **«Записати» (Record) is _not_ this component.** It is a group-level trigger above the drum with its own `.pay-*` sheet: no payment exists to open until the form is submitted, so it is not an item next-move. See `pages/me/feed/spec.md`.
- **The accept next-move is threaded through a concrete type** (`PaymentFeedItem.Payment`), not a formal `IFeedItem` next-move member — the same contract gap `SpaceDetail` names; pending ADR-level work.

## Discrepancies / backlog

- ~~**The row's context line shows a raw status.** `PaymentFeedItem` maps the payment status into `FlowCard`'s studio slot, so «Оплати» rows read a literal untranslated `Pending`. Tracked as **#2440**.~~ **RESOLVED (#2440)** — the status now goes through `PaymentStatusFormatter.Localize(...)` (`src/Web/FlowOS.Web/Payments/PaymentFeedItem.cs:24` → `PaymentStatusFormatter.cs:7-15`), so `Pending` renders as «Очікує». This spec was written today and this bullet rotted within the hour — which is precisely why every verdict in this sweep cites code, never another doc. (canon-rot sweep #2460)
