# RentChargeDetail — spec

| field | value |
|---|---|
| **Type** | `RentChargeDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/RentChargeDetail.razor` (new — #4642) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`PaymentDetail`](../PaymentDetail/spec.md) · [`DebtDetail`](../DebtDetail/spec.md) · **RentChargeDetail** |
| **Vocabulary** | FeedItem (expanded) — **rent-charge** kind, `RentChargeFeedItem` |
| **Board** | `canvas/RentChargeDetail.html`, `canvas/RentChargeDetailWaive.html` (phone sheet, the waive step), `canvas/DeskRentChargeDetail.html` (1440 panel); the ledger around it `canvas/RentLedger.html`, `canvas/RentCancel.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | shipped (#4642); sheet grammar applied (#6726); drawn as its boards (D52-D1, layer 4e of #10828) — (#4642, following #4625's domain-only `RentCharge`/DEC-096) |

The **expanded view of one rent receivable** — the drill-in of a rent row in the landlord's «Оплати» cell (`pages/me/feed`, host facet). Money the studio is **owed by a teacher it hosts**, sitting in the same list as money it has been paid and money a client owes it (§6b's family law: one list, not a second place to look).

FOCUS = **the amount owed and who owes it** — the payer's name is the row's context eyebrow (unlike `DebtDetail`'s status-word eyebrow: here the eyebrow genuinely names an entity, `RentChargeFeedItem.StudioNameIsEntityName` stays true).

## Why this is not `DebtDetail`

A debt is a **client's unpaid order**; a rent charge is a **teacher's rent obligation to the studio that hosted them** (DEC-094 rule 5, shaped by DEC-096). Different subject, different aggregate (`Leasing.RentCharge`, not `Payments.Order`), different next-move (settle/waive here; record-a-payment there). Reusing `DebtDetail` would mean stretching one sheet over two aggregates that happen to both read as "money owed" — exactly the false economy §6b's family law warns against: a group whose rows carry a *different kind* of next-move gets its own detail.

## What a rent-charge row is

A `RentCharge` in state `Due` — DEC-096's aggregate, `ITenantOwned` on the **landlord**. It carries the payer as a `RentPayer` subject VO (Practitioner or Studio, never a foreign key — DEC-011 (only its InstructorAssignment part is DEC-031's)), the fixed `AmountKopecks` (copied at record time, never read live off the lease), and the occurrence it is for as an opaque ref that this sheet never parses.

Only `Due` rows are actionable. `Settled`/`Waived`/`Cancelled` are terminal — DEC-096 gives none of them a reversal, so the sheet renders the outcome and offers only «Назад».

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Charge` | `RentChargeFeedItem` | — | **EditorRequired.** The full feed row (id, payer, amount, status). The hall, the window and the rate are one read of the rental behind the charge (`IRentChargeClient.GetFactsAsync`), made when the selection changes. |
| `LandlordTenantId` | `Guid` | — | **EditorRequired.** The studio the charge is owed to. |
| `OnResolved` | `EventCallback` | no-op | Raised after a **successful** settle or waive; the feed drops the row (the charge is terminal) and clears its selection. |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Назад» key. |

Actions morph the nav-dock via `ShellDockState`, like every §6b sibling — no per-detail button row.

## Content

- **Head** (boards `RentChargeDetail`, `DeskRentChargeDetail`) — an initials circle, the payer's display name (the display face, one line), and «оренда залу» under it.
- **Amount line** — the **amount owed** as the focus (`AdminMoneyDisplay.Format()`, e.g. «600,00 ₴», numeral face — **not** `Money.ToDisplay()`, #5803: this obligation has no public twin, same operator-surface shape as `DebtDetail`/`PaymentDetail`) between two hairlines, and at its end the ONE state outlined (see *Sheet grammar*).
- **Facts** — **Зал** (the hall's name; no row when the hall is gone), **Коли** («пт, 16 жовт., 19:00–21:00», the studio's own day and clock) and **Ставка** («300 ₴ за годину», the price over the hours; no row when the rental was never priced). They are the rental behind the charge, found by its occurrence key `rental-{request id}` in the landlord's own tenant; a charge for a class, a key that only looks like a rental, a rental of another studio, or a read that fails draws **no fact rows** and leaves the keys working. A charge records the amount, never the hall or the window — that is why they are read, not stored on it.
- **Waive-reason field** (board `RentChargeDetailWaive`) — appears only once «Списати» is chosen (see Dock below), **in place of «Ставка»** (the hall and the window stay): the caption «Причина списання» above a single underline in the take colour, the placeholder «Наприклад: домовились, що перше заняття — без оплати»; a single-line text input, the same law `DebtDetail`'s method radiogroup and `CollaborationsPage`'s End-reason field already use: an input that is the record's own argument lives in the body, never in a second sheet (§6b — a detail sheet must not open another sheet).
- **Terminal outcome** — when the charge is already `Settled`/`Waived`/`Cancelled`, the outcome is the sheet's one badge (*Sheet grammar* below); for Waived/Cancelled the recorded reason is a labelled **Причина** fact (its sentence where it is a known domain code, otherwise exactly as typed — resolved with `DomainErrorLocalizer.TryLocalize`, never `Localize`, whose unmapped fallback is «Error: <text>»; #6329).
- **Error** — a localized domain error under the body (`flow-inline-message-error`) when a transition is refused.

## Sheet grammar (#6726)

Follows [The sheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721) as read for [Money sheets](../DetailSheet/spec.md#money-sheets--the-amount-stays-the-hero-6726): the amount owed stays the hero.

- **The state is ONE badge**: «до сплати» (**wait**) · «Оплачено» (**ok**) · «Списано» · «Скасовано» (**term**). The outcome used to be a prose row; it is now the badge, so a terminal charge with no reason has **no fact row at all** — no empty band. A status with no word here draws no badge (never the enum name; #6726).
- **The reason is a labelled fact** — **Причина** left, the typed reason (or the sentence of a known domain code) right — drawn only when the charge carries one (Waived/Cancelled). The badge row sits under it, or directly under the hero when there is no reason.
- The waive-reason field (the sheet's one body input) is a form line, not a fact row; it appears only on a Due charge. The badge is dashed while the charge is still to be settled («до сплати»), solid once it is terminal.

## Dock

| State | The dock offers |
|---|---|
| **Due**, no waive prompt open | «Назад» (the drill-in key; the phone sheet and the 1440 panel draw only the two below) + «Списати» (secondary, opens the reason field) + **«Отримано»** (primary — settles immediately, no input needed: `RentCharge.Settle` takes no reason) |
| waive-reason prompt open | «Назад» + «Скасувати» (closes the prompt) + **«Списати»** (primary, **disabled** until the reason is non-blank) |
| a transition is in flight | the acting key shows "…" and disables; the other two stay as-is |
| a transition failed | dock re-enabled (transient failures must be retryable); the error renders in the body |
| **terminal** (Settled/Waived/Cancelled) | «Назад» only |

### Why «Отримано» needs no confirmation step and «Списати» does

`RentCharge.Settle(now)` takes no argument — DEC-096: the landlord's own tenant scope IS the enforcement (only a landlord can even reach a row it owns), so there is nothing further to state. `RentCharge.Waive(reasonCode, now)` refuses a blank reason at the domain (`rent_charge.reason_code_required`) — offering the key before that argument exists would be offered-then-refused, the named failure §6b calls out. So Settle acts on one tap and Waive gates on its own required input, mirroring exactly why `DebtDetail`'s Record key waits on a method choice.

## What this sheet deliberately does not offer

- **No «Скасувати нарахування» (Cancel) key.** `RentCharge.Cancel` fires when the occurrence itself never happened — a fact this module learns from Scheduling (`ClassCancelled`), not a landlord decision made by looking at a receivables list. Offering it here would let a landlord assert "this class didn't happen" from a money screen, which is not theirs to decide.
- **No amount edit.** The charge was fixed at the moment it was raised, from the lease's rate at that instant (DEC-098) — the same reasoning `DebtDetail` gives for not editing an order's amount.
- **No online-settle key.** DEC-096: FlowOS records the obligation and never moves the money; a settled row means the landlord attests it arrived by whatever means the two parties actually used.

## Open

- **A payer with no resolvable display name** (a practitioner profile never named, or one that has since been erased) falls back to a generic label (`RentChargeStateFormatter.PayerFallback`) rather than a raw GUID — stated here so a future richer identity lookup does not have to invent this rule twice.
