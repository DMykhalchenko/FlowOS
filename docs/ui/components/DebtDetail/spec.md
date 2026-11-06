# DebtDetail — spec

| field | value |
|---|---|
| **Type** | `DebtDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/DebtDetail.razor` (planned — #3478) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`EventDetail`](../EventDetail/spec.md) · [`StudentDetail`](../StudentDetail/spec.md) · [`SpaceDetail`](../SpaceDetail/spec.md) · [`PaymentDetail`](../PaymentDetail/spec.md) · **DebtDetail** |
| **Vocabulary** | FeedItem (expanded) — **debt** kind |
| **Board** | `canvas/Payments.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | shipped (#3478); sheet grammar applied (#6726) — (#3478; design ruled by Tesseract in the team chat 2026-07-31 under the delegated ruling, parent epic #3411) |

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
| **partially settled**, no method chosen yet | «Назад» + **«Записати»** (primary, **disabled** until a method is picked) — records the *remainder*, not the order's original total |
| record in flight | «Назад» + «Записати» (disabled, busy) |
| record failed | «Назад» + «Записати» (re-enabled — a transient failure must be retryable; the error renders in the sheet, not on the row) |

### The partial case: recording the remainder (#6405, the DEC-150 follow-up)

The first draft of this spec put «Записати» on a partially settled order and the domain refused it. `RecordOfflinePayment` keyed the settlement row by the order's subject reference, and `provider_order_ref` is **unique per tenant** (`uq_payments_tenant_order_id`) — precisely so an incoming provider callback resolves exactly one row (ADR-0017). A second settlement under the same reference was refused with `payment.order_already_recorded`, so the key would have been **offered and then refused** — the failure the family law names outright: *a key that is offered and then refuses is worse than one that was never offered* (§6b). The sheet answered by offering nothing on the partial case rather than faking it, and filed the gap instead of papering over it.

**DEC-150 (#6396) closed that gap, and #6405 is the sheet-side follow-up it named.** `RecordOfflinePaymentHandler` now takes the first settlement under the bare subject reference and every settlement past it under its own `:desk:<n>` reference on the **same** order — refused while an online attempt is still in flight (`payment.checkout_still_open`), while the amount exceeds what is still owed (`payment.amount_exceeds_outstanding`), or, the same `payment.order_already_recorded` the section above named, when someone else has already fully settled the order in the moment between this sheet's load and its own record call (`OutstandingKopecks` reads `<= 0` when the handler actually runs). All three refusals render as a localized sentence in the sheet body (`DomainErrorLocalizer`, never a raw code) and leave the key enabled so a transient race is retryable — the same shape every other refusal in this sheet already takes.

«Записати» calls the **existing** `IHostPaymentClient.RecordOfflineAsync` scoped to **this order's** subject reference — no new command — with the amount set to `OutstandingKopecks` (the remainder, which for a wholly unsettled order equals the order's total). That matters twice over: the settlement lands against the same order the pay key reads, so recording here withholds the student's «Оплатити» key by settling the balance rather than by writing a row that merely looks settled; and the amount passed can never itself exceed what is owed **at load time**, so `amount_exceeds_outstanding` (and `order_already_recorded`, its `outstanding <= 0` limit) are defensive backstops against a race — a settlement landing between this sheet's load and its own record call — not a path this sheet triggers by construction.

A debt row with a settlement attempt already in flight never reaches this sheet at all — the feed drops it (#3638, above) — so `checkout_still_open` here is specifically that race: an online attempt starting in the moment between this row loading and «Записати» being pressed. `order_already_recorded` is the same race one step further along: a second desk session, or an online attempt that completed, settling the order first.

## Sheet grammar (#6726)

Follows [The sheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721) as read for [Money sheets](../DetailSheet/spec.md#money-sheets--the-amount-stays-the-hero-6726): the **outstanding** amount stays the hero.

- **The state is ONE badge**, under the last fact row and above the method rows: «Не оплачено» (nothing settled yet) or «Оплачено частково» — the same two words the feed row's eyebrow uses (`State.Debt.Unpaid` / `State.Debt.PartiallyPaid`), tone **wait** in both: a debt is by definition waiting on a payment.
- **«Уже сплачено» is a labelled fact** — label left, «N ₴ з M ₴» right — and still appears only when something has been settled.
- The method radiogroup is the record action's input and is unchanged.

## What this sheet deliberately does not offer

- **No «списати» (comp) key.** Waiving a charge is a decision with its own record (`RecordComp`, #3416) and its own place — the moment the host adds the participant. Offering it here as a second waiver path would make the same act reachable from two surfaces with different context, and a waiver made from a money list has no participant in front of it to justify it.
- **No editing of the amount.** The order's amount was fixed when the obligation arose (#3485); changing what is owed is a decision, not a side effect of looking at it. Re-pricing belongs to #3447's reconciliation, not here.

## Open

- **A debt row for a client with no platform identity** carries a CRM display name and no actor. Nothing in this sheet needs the actor, but the recorded settlement's payer follows the #3416/#3485 rule (linked actor, else CRM id) — stated here so the two paths cannot drift apart.

## Owning studio (#6748, follows #6743)

Where the list spans studios — a teacher's «Оплати» (#6293) — a debt row says whose it is, exactly as a payment row does (see [PaymentDetail → Owning studio](../PaymentDetail/spec.md#owning-studio-6743-owner-review-2026-10-01)): the studio follows the amount on the row's detail line («250,00 ₴ · Сакура»), and this sheet gets a labelled fact row **«Студія»** (label left, name at the right edge) **first** in its rows — which now exists even on a wholly unsettled debt, whose only other row («Уже сплачено») is absent. Source: `OutstandingOrderDto.TenantId`, set only by the payee-scoped query; `TeacherPaymentClient` resolves the name once per distinct tenant → `HostDebtView.StudioName`. The tenant-scoped reads leave it null and nothing is drawn — the studio there is constant. A tenant that cannot be named is null, never a GUID.


## Keys — «Прибрати», «Нагадати», «Скасувати борг» (#9386, boards `DebtDetail`, `DebtCancel`)

The dock holds four keys (D52-K1): **«Прибрати»** · **«Нагадати»** · **«Скасувати борг»** (rose) · the primary «Зафіксувати платіж»; «Назад» is the drill-in exit and is not counted.

- **«Прибрати»** runs at once: it hides the order from the host's «Потребує дії» (`Order.HostHiddenAt`); the debt stays on the order, in «Усе» and in the debtor's own «Оплатіть до». Nothing is recorded.
- **«Нагадати»** asks the feed, which owns the one reminder path of a debt row (rate limit and notice).
- **«Скасувати борг»** only OPENS a confirmation: a `FlowConfirmStep` that replaces the body (D41-F6a — a step, not a sheet over a sheet), with «Назад» and the destructive key; the focus never lands on the destructive key. It voids the order (`Order.Void`, reason `host.dismissed`) and is refused once money is collected (`payment.order_has_settlements`, said in words on the step). The ratified board `DebtCancel` draws this step as a sheet without «Назад»; `DockDangerKeyRatchetGuardTests` allows `DockKeyKind.Danger` only inside `FlowConfirmStep`, so the code follows the canon step and the board is to be redrawn (owner's choice, 2026-11-04).
