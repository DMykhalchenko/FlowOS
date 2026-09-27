# DebtDetail — spec

| field | value |
|---|---|
| **Type** | `DebtDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/DebtDetail.razor` (planned — #3478) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`EventDetail`](../EventDetail/spec.md) · [`StudentDetail`](../StudentDetail/spec.md) · [`SpaceDetail`](../SpaceDetail/spec.md) · [`PaymentDetail`](../PaymentDetail/spec.md) · **DebtDetail** |
| **Vocabulary** | FeedItem (expanded) — **debt** kind |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-first, not yet implemented (#3478; design ruled by Tesseract in the team chat 2026-07-31 under the delegated ruling, parent epic #3411) |

The **expanded view of one unsettled order** — the drill-in of a debt row in Стрічка's «Оплати» cell (`pages/me/feed`, teacher/host facet).

FOCUS = **the amount still owed** — not the class price. What the host decides here is what to do about the outstanding balance, so the balance is what the sheet is about.

## Why this is not `PaymentDetail`

A debt is **the absence of a settlement**, and `PaymentDetail` renders a `Payment` row. Reusing it would mean synthesizing a `PaymentDto` for a payment that does not exist — fabricating exactly the record whose absence is the defect (#3478, and the same class of fault as #3416's missing settlement marker). A row that stands for a debt must be its own kind, or every count of "payments" silently includes things nobody paid.

The two are siblings, not one component with a flag: they answer different questions («is this receipt accepted?» vs «is this balance settled?»), and §6b's family law is that a group whose rows carry a **different kind** of next-move gets its own detail.

## What a debt row is

An **order with an outstanding balance** — `Order.OutstandingKopecks(settlements) > 0` (ADR-0017 / DEC-072: paid-state is derived from the order's balance and never stored). Orders exist from the moment the obligation arises (#3485), so an unpaid booking has one.

Debt rows are **merged into the same list** as pending payment rows, above «зараз» — not a separate section. A host's money view is one list of what needs attention; splitting it into «payments» and «debts» would make the two competing places to look, and the whole point of #3478 is that money the studio has **not** received belongs in the same view as money it has.

### But an order with a settlement attempt in flight is NOT a debt row (#3638)

A `Pending` payment settles nothing — deliberately (`SettlementLine.SettledKopecks`: *an attempt in flight is not a payment*) — so its order still reads as outstanding and **both** queries return it. Every unfinished online checkout therefore produced two rows for one obligation: «Очікує» and «Не оплачено», named through different id spaces (`booking.client_id` is the CRM client, `payments.client_id` the linked actor), so they did not even read as the same student.

The payment row wins, and not merely because two rows are one too many. **This sheet's key cannot work on such an order.** «Записати» calls `RecordOfflineAsync` under the order's subject reference, and `RecordOfflinePaymentHandler` refuses with `payment.checkout_still_open` while an attempt under it is still in flight (DEC-150) — which this one is. So the debt row was offering a key that would be refused: §6b's named failure, the same one the partial-settlement case below is written around. Suppressing the row deletes a broken key; it hides nothing, because the payment row states the same obligation and carries the move that actually applies to it.

The debt row **returns on its own** once the attempt expires or fails — the order is outstanding again with no live row against it, and «Записати» works again. Nothing needs to remember to put it back.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Debt` | `DebtFeedItem` | — | **EditorRequired.** The full feed row (order id, subject, client display name, amount due, outstanding); no fetch. |
| `TenantId` | `Guid` | — | **EditorRequired.** The tenant the order belongs to. |
| `OnRecorded` | `EventCallback` | no-op | Raised after a **successful** record; the feed drops the row (the balance is settled) and clears its selection. |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Назад» key. |

Actions are **not** parameters — they morph the nav-dock via `ShellDockState`, like every other member.

## Content

- **Hero** — the client's display name as the ctx eyebrow; the **outstanding amount as the focus** (`AdminMoneyDisplay.Format()`, e.g. «1 500,50 ₴», numeral face); what the debt is for (the order description) as the sub-line. **Not** `Money.ToDisplay()` (the internal invariant "1500.50 UAH" form) — this is an operator-only surface with no public twin, the exact shape `AdminMoneyDisplay` exists for (#5727). This line cited `Money.ToDisplay()` until #5803, which is how the hero and the feed rows it drills in from both regressed to the bare invariant form the day #5727 fixed everything *else* on this cell.
- **Partial-settlement line-row** — shown **only** when something has already been settled against this order: «сплачено N ₴ з M ₴». Absent when nothing has been paid, because a row saying «сплачено 0 ₴» reads as an event that happened.
- **Method rows** — the same `role="radiogroup"` (готівка · термінал · онлайн) `PaymentDetail` uses, and for the same reason: it is the record action's **input**, so it lives in the body and the dock key waits on it. No second sheet opens to ask (§6b — a detail sheet must not open another sheet).
- **Error** — a localized domain error under the methods (`flow-inline-message-error`) when a record is refused.

## Dock

| State | The dock offers |
|---|---|
| **wholly unsettled**, no method chosen yet | «Назад» + **«Записати»** (primary, **disabled** until a method is picked) |
| record in flight | «Назад» + «Записати» (disabled, busy) |
| record failed | «Назад» + «Записати» (re-enabled — a transient failure must be retryable; the error renders in the sheet, not on the row) |
| **partially settled** | **«Назад» only** — see below |

### The partial case offers nothing, and that is the correction the domain forced

The first draft of this spec put «Записати» on a partially settled order too. **The domain refuses it.** `RecordOfflinePayment` keys the settlement row by the order's subject reference, and `provider_order_ref` is **unique per tenant** (`uq_payments_tenant_order_id`) — precisely so an incoming provider callback resolves exactly one row (ADR-0017). A second settlement under the same reference is refused with `payment.order_already_recorded`.

So on a partially settled order that key would have been **offered and then refused** — the failure the family law names outright: *a key that is offered and then refuses is worse than one that was never offered* (§6b). Settling a remainder needs a command that appends a settlement to a **known order** under a **fresh** provider reference, which does not exist today. The sheet says so plainly instead of faking it, and the gap is filed rather than papered over.

**Since DEC-150 (#6396) the domain takes it**: a desk settlement past the first gets its own `:desk:<n>` reference on the same order, refused only while an online attempt is in flight or above what is still owed. So what remains is this sheet's own key — the follow-up DEC-150 names. Until it ships the partial case still offers nothing, and the reason above is history, not the current constraint.

«Записати» calls the **existing** `IHostPaymentClient.RecordOfflineAsync` scoped to **this order's** subject reference — no new command. That matters: the settlement lands against the same order the pay key reads, so recording here withholds the student's «Оплатити» key by settling the balance, not by writing a row that merely looks settled.

## What this sheet deliberately does not offer

- **No «списати» (comp) key.** Waiving a charge is a decision with its own record (`RecordComp`, #3416) and its own place — the moment the host adds the participant. Offering it here as a second waiver path would make the same act reachable from two surfaces with different context, and a waiver made from a money list has no participant in front of it to justify it.
- **No editing of the amount.** The order's amount was fixed when the obligation arose (#3485); changing what is owed is a decision, not a side effect of looking at it. Re-pricing belongs to #3447's reconciliation, not here.

## Open

- **A debt row for a client with no platform identity** carries a CRM display name and no actor. Nothing in this sheet needs the actor, but the recorded settlement's payer follows the #3416/#3485 rule (linked actor, else CRM id) — stated here so the two paths cannot drift apart.
