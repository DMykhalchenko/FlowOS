# TerminalChargeSheet — spec

| field | value |
|---|---|
| **Type** | *(not a component of its own — a shared BEHAVIOR, described once here and implemented independently in each host)* |
| **Hosts** | [`EventDetail`](../EventDetail/spec.md) — phase 3 of `Step.AddByPhone` (walk-in and booking-by-phone, one shared phase, #6362/#6397) · [`DetailSheet`](../DetailSheet/spec.md)'s `RecordPaymentSheet` row — the desk's generic «Записати платіж» record, today's only entry point for a membership sold in person (see *Scope note — membership purchase* below) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a (dock action) · §6b (detail-sheet family law — no nested sheet, no bespoke `.xxx-sheet-acts` row) |
| **Related pages** | [`payments/mono-terminal/return`](../../pages/payments/mono-terminal/return/spec.md) — the return page this behavior's in-flight state opens toward |
| **Vocabulary** | Detail-sheet body state (in-flight) — not its own archetype; each host renders it inside its own existing sheet/step |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | canon for #6424 — no code shipped when this was written; this spec is the design source the task's DoD requires before code |

## What this is

The desk entry point for a **Monobank Tap-to-Phone (T2P)** charge (DEC-151, epic #6359): the payee's own
phone becomes the card reader (D52-X49). The domain side (#6406–#6409) is complete and has no caller — this is that
caller, described once so the two hosts that need it (a class's walk-in/booking desk-settlement step, and
the generic desk payment record) implement the same behavior rather than two different ones.

**Not a new sheet, not a new archetype.** T2P is a third payment METHOD alongside the ones each host
already offers (QR / Готівкою on `EventDetail`; cash / pos / online on `RecordPaymentSheet`) — it adds a
method, and a body state for while that method is in flight. Per §6b, neither host opens a second sheet
for it: the in-flight state renders inline, in the same body, exactly where the method chooser was.

**Label collision, resolved.** `EventDetail`'s dock has no existing "terminal" key, so its new one is
labelled «Термінал» outright. `RecordPaymentSheet` already has a `pos` method labelled «Термінал»
(a manual record of a card payment taken on a terminal FlowOS is not integrated with — «POS/безконтактно»)
— reusing that word for this new, DIFFERENT method (an active async monobank charge) would read as a
duplicate option. There it is labelled **«Tap-to-Phone»**, sub-labelled «Термінал by mono» to name the app.

## Gate — when the method appears

**Rail-agnostic in principle (DEC-151), scoped to monobank only for THIS task.** `StartMonobankTerminalChargeCommand` is
the only Start command that exists; PrivatBank's own terminal (`PaymentProvider.PrivatBankTerminal`) is
charged through the rail-neutral `InitiatePosChargeCommand` but needs an operator-typed `PosOperationToken`
from the terminal's own token.php flow — a different UX shape this task does not build. **Open question,
not resolved here:** whether PrivatBank's terminal gets the same one-tap entry point later, or keeps a
token-entry flow of its own. Until then, the key's gate is monobank-specific:

> `HasTerminalRail` = the money's **payee** holds a `Connected` `IPaymentProviderConnectionRepository` connection for
> `PaymentProvider.MonobankTerminal` — the same shape `EventDetail`'s existing `HasOnlineRail` already
> reads (`WalkInPaymentClient.StateAsync`), just narrowed to one provider instead of `.IsOnline()`.

No connection → no «Термінал» key: a key must not offer what it cannot do (#5014/#5175's rule, already
governing the QR key's own absence with no online rail).

**Whose terminal (D52-X49, #11727).** It is the payee's: a studio's for studio money, the renting
practitioner's own for the money of their class in a rented hall — never the studio's for that. On
`EventDetail` a practitioner payee without a connected rail has **no** terminal row (board
`PayOnSiteRented`); a studio keeps its inactive «скоро» row (`PayOnSite`). Their handoff names the
return page too, which reads their money by payee (#11731); the open step's own poll usually answers first.

## Entry, in-flight, settlement — one shape, both hosts

1. **Tap «Термінал».** The amount is whatever the host's existing amount field already holds (the
   priced-class field on `EventDetail`; the amount `FlowLineField` on `RecordPaymentSheet`) — no separate
   amount ask, same as QR/cash/pos/online today.
2. **The Start call returns a deeplink.** The universal link that opens **«Термінал by mono»** on the
   operator's own phone (DEC-151) — never the client's. Rendered the same grammar the QR key already
   established for "a phone that cannot act on this by itself": a caption line plus **the link beside it**
   (`<a target="_blank" rel="noopener">`), so a desktop/tablet host can still open it, and a host on the
   phone itself can tap through directly.
3. **The body shows a waiting line** (`role="status"`, "Очікуємо підтвердження від банку…") — **no accept
   key while it waits**, the same reason `PaymentDetail`'s pending-online row shows none above the fold
   (#6436): a charge in flight is settled by the bank's answer, not by a person clicking something.
4. **Settles itself, via a bounded client poll** — the #6441 pattern (`PeriodicTimer`, **5s interval, 10min
   cap**), reading the payment's own status. Each host implements its own narrow read for this (see
   *Behaviour notes — no shared poll code* below) rather than depending on the other's. On leaving
   `Pending`:
   - **Completed** → the body clears to the host's own ordinary settled shape (walk-in: «Оплата
     зарахована», same line `Готівкою` already shows; `RecordPaymentSheet`: the sheet closes and raises
     `OnRecorded`, same as a cash/pos/online record closing today) — no separate "T2P success" screen.
   - **Failed / declined** → the body shows the refusal line and returns the method chooser so the host can
     retry (tap «Термінал» again — see *Retry* below) or fall back to cash.
   - **Cap reached, still Pending** → the poll simply stops (matches #6441's own precedent: "a tab left
     open unattended... goes back to catching up on the next load"). The charge is not lost — it is still a
     real `Payment` row the desk can settle another way (see *Reachable again* below).
5. **The return page** (`/payments/mono-terminal/return/{paymentId}`) is what the OPERATOR'S OWN device
   shows if the terminal app itself redirects back into the browser rather than returning focus to the tab
   already running the poll (a cold app-switch, or the charge opened on a different device than the one
   watching it). It runs the identical poll, independently — it does not know which host or sheet started
   the charge, so it has no "back to the booking" link of its own. See its own spec for what it renders.

## Refusals

Rendered exactly where every other refusal on the host already renders (the shared `flow-inline-message-error`
slot under the method chooser / phase body) — never a raw code, through `DomainErrorLocalizer`:

| Code | When | Copy (uk) |
|---|---|---|
| `payment.terminal_integrator_not_configured` | Platform-wide: FlowOS's own monobank integratorId is not yet issued (#6410, open) | «Оплата через «Термінал by mono» поки недоступна — платформа ще не підключена до monobank.» |
| `payment.pos_provider_not_connected` | The tenant's own monobank terminal connection dropped between page-load and tap — the gate above should make this rare, not impossible | «Термінал не підключено. Перевірте підключення в налаштуваннях.» *(new — see Behaviour notes)* |
| `payment.terminal_charge_in_progress` | A previous attempt on this order is still live and younger than the 2-minute retry window (DEC-151 point 5) | «Попередня оплата через «Термінал by mono» ще триває. Зачекайте хвилину й спробуйте знову.» |

## Retry — no client-side special case

**DEC-151 point 5 already implements retry-replaces-stale-attempt server-side.** The host does not need its
own "cancel and retry" affordance: tapping «Термінал» again calls the same Start command, which asks the
bank about the previous attempt and — only if the bank conclusively says pending/not-found **and** the
attempt is older than 2 minutes — expires it and starts a fresh one in the same commit. An attempt the bank
still calls live refuses with `terminal_charge_in_progress` (table above). The UI's only job is to let the
host tap the same key again; it carries no attempt id of its own to manage.

## Reachable again (no bespoke "resume" UI)

Leaving the step/sheet before the charge settles does not lose it — the same "payment need not happen now"
philosophy `EventDetail`'s own spec already states for cash/QR. A T2P `Payment` row is `PaymentProvider.MonobankTerminal`,
which is **not** `IsOnline()` — so it does **not** fall into `PaymentDetail`'s "pending online" branch
(#6436, scoped to monobank/LiqPay's own online checkout). It surfaces on the «Оплати» cell as an ordinary
pending row instead, openable in `PaymentDetail`, which offers the ordinary three-method «Прийняти» chooser
(Готівка · Термінал · Онлайн) — a host can manually accept it there if the bank's answer is known out of
band, or simply retry the terminal tap from the class/record surface again. **No new UI was built for this
path** — it falls out of the existing pending-payment surface for free.

## Behaviour notes

- **No shared poll code between the two hosts, on purpose.** `EventDetail` and `RecordPaymentSheet` are
  different client types (`IWalkInPaymentClient` / `IHostPaymentClient`) with different authorization
  shapes (conductor-of-a-class vs. host-of-a-tenant) — the same reason `PaymentDetail`'s own #6441 poll is
  not shared with anything else today. Each implements the same 5s/10min `PeriodicTimer` shape against its
  own narrow status read. If a third host needs this, factoring a shared poller becomes worth its own
  weight; until then, one more small, mirrored implementation is cheaper than an abstraction two call sites
  don't yet justify.
- **`payment.pos_provider_not_connected` had no localized copy before this task** — it was a raw string
  literal (`InitiatePosChargeCommand`/`StartMonobankTerminalChargeCommand`), not a `DomainErrorCodes`
  constant, and `DomainErrorLocalizer` had no entry for it. It could not previously be reached from any UI
  (no caller existed), so the gap was invisible. This task gives it a constant and both locales, since it
  is now reachable (the race the gate above names).
- **The deeplink is a universal link, not a QR.** Unlike the online checkout's QR (#6360, scoped to a
  client-facing hosted page), nobody scans anything here — the link is meant to be tapped on the SAME
  device that is already looking at FlowOS, which is why it renders as a link beside the caption rather
  than a `FlowQrCode` plate. A QR would ask the operator to photograph their own phone.
- **Amount editability while in-flight**: same rule QR already has — the amount field is not shown/editable
  once a charge is in flight (an attempt already put to the bank cannot be retargeted at a different
  amount); a new amount means a new attempt after the previous one resolves or supersedes.

## Scope note — membership purchase

**There is no dedicated "sell a membership" desk order today.** `MembershipPurchaseOrderId` only exists on
the PUBLIC self-serve purchase page (`pages/s/[Slug]/buy/[PlanId]`) — an admin/desk equivalent that
provisions a real membership-purchase order does not exist in this codebase. The issue's third entry point
("the membership sheet") is therefore `RecordPaymentSheet`'s existing generic desk record («Записати
платіж» / `ClientDetail`'s «Оплата»): a synthetic `manual:{guid}` order, exactly as cash/pos/online already
record against today. A T2P charge through it inherits the same limitation those three already have — no
link back to a real membership grant, a host-typed description standing in for one. Building a real
desk membership-sale order (mirroring `EventDetail`'s per-class order) is a separate, larger task; this one
only adds the method to the record sheet that exists.

## Discrepancies / backlog

- **PrivatBank terminal has no equivalent one-tap entry point.** Its own connection already exists
  («Термінал ПриватБанку», settings) but its charge needs an operator-typed `PosOperationToken`; whether it
  gets folded into this same gate (rail-agnostic `HasTerminalRail`) or keeps a separate token-entry flow is
  an open product question, not resolved by this task.
- **No live UI test against a real monobank test terminal** (Definition-of-Done item 4 on #6424) — blocked
  on FlowOS's own `integratorId` being issued by monobank support (#6410). States rendered/verified here are
  screenshot- and unit/component-level only until that unblocks.
