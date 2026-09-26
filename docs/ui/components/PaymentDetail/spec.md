# PaymentDetail — spec

| field | value |
|---|---|
| **Type** | `PaymentDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/PaymentDetail.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`EventDetail`](../EventDetail/spec.md) · [`StudentDetail`](../StudentDetail/spec.md) · [`SpaceDetail`](../SpaceDetail/spec.md) · **PaymentDetail** · [`DebtDetail`](../DebtDetail/spec.md) |
| **Vocabulary** | FeedItem (expanded) — payment kind |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — shipped (#2434, the third and final slice of #2416; canon written #2441); settle action added #3444; settle action calls the real LiqPay refund API #3419; contact reach + CRM link added #6142; the record rows (method · created · failed · refund reason) added #6317 |

The **expanded view of one pending client payment** — the drill-in of Стрічка's «Оплати» cell (`pages/me/feed`, teacher/host facet). Before #2434 the row opened a bespoke `.pay-*` Accept dialog directly; folding it onto the standard row law made acceptance a **dock action on an item-open sheet**, with the payment-method choice as the sheet's own body input.

FOCUS = **the amount** — it is what the accept decision is about; the client and what the payment is for are the context around it.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Payment` | `PaymentFeedItem` | — | **EditorRequired.** The full feed row; no fetch. |
| `TenantId` | `Guid` | — | **EditorRequired.** The tenant the payment belongs to; the feed resolves it from the signed-in practitioner's claims. |
| `OnAccepted` | `EventCallback` | no-op | Raised after a **successful** accept; the feed drops the payment (it is no longer pending) and clears its selection. |
| `OnSettled` | `EventCallback` | no-op | **(#3444)** Raised after a **successful** settle (`RefundOwed` → `Refunded`, confirmed by the provider — **#3419**); the feed updates the row in place — it stays visible in the settled history, now showing the refunded record. NOT raised when the provider outcome is ambiguous (see States) — the row stays `RefundOwed` until the reconciliation worker or a retry resolves it. |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Назад» key. |

Actions are **not** parameters — they morph the nav-dock via `ShellDockState`. The accept call (`IHostPaymentClient.AcceptAsync`) and the settle call (`IHostPaymentClient.SettleRefundAsync` → `SettleRefundHandler` → the real LiqPay refund API, **#3419**, superseding the #3444 no-provider-call shape) both live in this component, which owns the busy/error state their dock keys read.

## Content

- **Hero** — the client's display name as the ctx eyebrow (falls back to a generic label when the payment carries none); the **amount as the focus** (`AdminMoneyDisplay.Format()`, e.g. «1 500,50 ₴», numeral face — never raw kopecks). **Not** `Money.ToDisplay()` (#5803) — a payment has no public twin, the operator-surface shape `AdminMoneyDisplay` exists for, same as its `DebtDetail`/`RentChargeDetail`/`OrderDetail`/`CreditDetail` siblings on this same feed cell. The payment description as the sub-line.
- **Contact reach + CRM link (#6142)** — a `tel:` phone glyph, a `mailto:` email glyph, and a link into the client's CRM card (`/admin/crm/{id}`), each independent and each **omitted entirely** when not held — never a dead glyph, never a placeholder dash, same grammar as `EventDetail`'s roster reach (`docs/ui/components/EventDetail/spec.md` → contact-reach precedent). Renders in **every** sheet state (pending/settled/refund-owed): it is part of the shared hero, not re-derived per state. See *Behaviour notes* below for where this data comes from and why it needed its own fetch.
- **Record rows (#6317)** — the line-rows that make the sheet the record of what happened rather than a hero and one date. Each is **omitted when the payment does not know it** — never a dash, never a raw code:
  - **Спосіб** (method) — the host's own choice when one was recorded (`AcceptedMethod`: готівка · термінал · онлайн · подаровано for a comp), otherwise the rail that took the money (`Provider`: онлайн · monobank / онлайн · LiqPay / термінал · ПриватБанк). A method string this sheet has no label for is omitted, not printed.
  - **Створено** (created) — `CreatedAt`, in **every** state, pending included: for a pending row it is how long the payment has been waiting, which is what tells an abandoned online checkout (created days ago, rail known) from one in progress.
  - **Прийнято / Оплачено** (accepted / completed) — unchanged (#2479, #5388).
  - **Не вдалося** (failed) — `FailedAt`, when a checkout failed. Before #6317 a failed payment opened onto a hero and an empty pane: the settled half rendered no row for it at all.
  - **Потрібно повернути / Повернено** (refund-owed / refunded) + the **reason** as the row's sub-line (`RefundReason`, through `PaymentRefundReasonFormatter` — бронювання скасовано · замовлення скасовано · замовлення анульовано після оплати · оплата надійшла після збою · провайдер повернув кошти · сума не збіглася · студія повернула кошти). The reason is a CODE, so an unrecognised one (a free-text support reason) is omitted rather than printed raw.
- **Method rows** — the three payment methods (готівка · термінал · онлайн), a real `role="radiogroup"` with `aria-checked` (the retired dialog used plain buttons with neither). This is the accept's **input**, which is why it sits in the body: the dock key waits on it rather than a second sheet opening to ask.
- **Error** — a localized domain error under the methods (`flow-inline-message-error`) when an accept is refused.

## Two states, because the cell now carries two halves (#2479)

«Оплати» is a **window** on the «зараз» axis, not a pending-only list: pending payments above, **settled history below**. So this sheet has two shapes, and which one it takes is decided by the payment's status — never by a parameter the caller passes:

| The payment is… | The sheet shows | The dock offers |
|---|---|---|
| **pending** | amount hero + **Створено** (+ **Спосіб** when a rail is known, #6317) + the three payment-method rows (the accept's input) | «Назад» + **«Прийняти»** (primary, gated on a method being chosen) |
| **settled** (accepted · completed without a host present · failed · refunded) | amount hero + a **record** of what happened — method, created-on, accepted-on / completed-on / failed-on, refunded-on with its reason (#6317) — no method chooser, because there is nothing to accept | **«Назад» only** |
| **refund-owed (#3444/#3419)** | amount hero + the record rows + the refund-owed-on line-row **with its reason** (#6317) — the obligation is still open; **+ an "awaiting verification" line-row (#3419)** when the last attempt came back ambiguous | «Назад» + **«Повернути»** (the settle action) — stays enabled on an ambiguous outcome, since the obligation is still open and a host may retry |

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
| **`RefundOwed` (#3444)** | «Назад» + **«Повернути»** (`check`, primary) — the settle action |
| Settle in flight | «Назад» + «Повернути» disabled |
| Settle refused (**#3419**: the provider explicitly rejected the refund) | «Назад» + «Повернути» **re-enabled**; the localized error shows in the sheet, row stays `RefundOwed` |
| Settle result unknown (**#3419**, ruling #6: a timeout or an ambiguous provider response) | «Назад» + «Повернути» **re-enabled**; a neutral "awaiting verification" notice shows — never phrased as success or failure, since neither is known yet — row stays `RefundOwed` |
| Settle succeeded | — the row updates in place to **refunded**, dock returns to «Назад» only |

## Behaviour notes

- **Refund of a still-pending row is not here, by design.** A *pending* row is never a candidate for Refund — that needs a completed settlement first.
- **But `Pending` stopped meaning "a charge awaiting confirmation", and this bullet's old reasoning is how that went unnoticed (#5084).** It used to argue the point from the query — *the pending group filters to `PaymentStatus.Pending`* — which was sound until #3419 made a refund ATTEMPT its own `SettlementKind.Refund` row, created `Pending` and saved before the provider call. `GetByTenantAsync` filters on tenant and status only, so those attempts were returned by `GetPendingPaymentsForHost` and rendered here as rows awaiting acceptance: a host could accept a refund, and the ledger would record money *received* on the row that exists to send money *out*. The premise was invalidated by a change three slices later, and the spec kept asserting it — the same canon-rot this file already documents one bullet down, which is why the rule is to cite the invariant rather than the query that currently happens to enforce it.
- **A refund attempt is never shown here, and can never be accepted.** `Payment.Accept` refuses a `SettlementKind.Refund` row outright (`payment.refund_not_acceptable`) — that is the invariant. What keeps the row off the surface is this cell's own source, `GetTenantPaymentsInWindowQuery`, which excludes that kind: a key offered and then refused is what page-canon §6b forbids, and this cell already applies the same rule one query down (#3638 drops the debt row whose «Записати» would be refused, and says removing an unusable key is not removing information). Nothing is hidden by it — per DEC-069-A ruling #1 the attempt never mutates the charge it reverses, so the row a host reads is the ORIGINAL, which flips `RefundOwed` → `Refunded` on its own.
- **And note which query that is.** `GetPendingPaymentsForHostQuery` sounds like this group's source and is not — its only caller, `HostPaymentClient.GetPendingAsync`, has no production call site, while a comment in `FeedPage.razor` still names it "this group's source". #5084's first fix went to that query on the strength of the name, and worked on nothing. The bullet above cites the query the cell actually calls, which is the whole discipline this section keeps failing to apply to itself.
- **`RefundOwed` now has a settle action (#3444, superseding DEC-069/#3415's read-only shape).** Cancelling a booking whose payment was `Completed`/`Accepted` transitions its Charge/Cash settlement row to `RefundOwed` (`Payment.MarkRefundOwed`, via `PaymentRefundOwedOnBookingCancellationHandler`) — a Comp/WriteOff row is never flagged, since it moved no money to owe back. This sheet shows the refund-owed-on line-row **and** a «Повернути» dock key.
- **The settle action now calls the real LiqPay refund API (#3419, DEC-069-A).** «Повернути» invokes `IHostPaymentClient.SettleRefundAsync` → `SettleRefundHandler`, which creates a `SettlementKind.Refund` attempt row against the same order and calls `IRefundProvider.RefundAsync` on the rail that took the money — **LiqPay and monobank** (DEC-069-A ruling #3; the rail is resolved from `Payment.Provider` per #5054, and monobank's implementation landed in #5057). A rail with no implementation still refuses before writing anything, with the translated `payment.refund_provider_unsupported`. The original `RefundOwed` row is **never mutated directly by this call** (ruling #1) — it flips to `Refunded` only once the ledger shows nothing outstanding. A provider outcome is one of three things (ruling #6): confirmed success (row updates to refunded, `OnSettled` fires), confirmed rejection (the existing "Settle refused" state, unchanged from the reader's point of view), or **ambiguous** (new "Settle result unknown" state above) — a timeout is never presented as either success or failure, and the obligation stays open for a retry or the background reconciliation worker. A host attesting a refund happened out of band (DEC-069-A ruling #5, `RefundPaymentCommand`/`Payment.MarkRefundedManually`) has **no UI surface in this sheet** — it is an internal typed path for support tooling, not a dock key, until a real need for one is shown.
- **«Записати» (Record) is _not_ this component.** It is a group-level trigger above the drum with its own `.pay-*` sheet: no payment exists to open until the form is submitted, so it is not an item next-move. See `pages/me/feed/spec.md`.
- **The accept next-move is threaded through a concrete type** (`PaymentFeedItem.Payment`), not a formal `IFeedItem` next-move member — the same contract gap `SpaceDetail` names; pending ADR-level work.
- **Contact reach breaks this component's own "no separate fetch" rule, on purpose (#6142).** Every other line on this sheet is already on the loaded feed row (component-canon §6b: "a member that needs no fetch... PaymentDetail carries no loading/error state"). The payer's real CRM contact is deliberately **not** on that row — `PaymentFeedItem`'s own `ClientId` stays `Guid.Empty` (#5698: "the row's subject is the payment RECORD... not one identifiable payer") — so showing it here needed a genuinely separate read. `IHostPaymentClient.GetAsync(tenantId, paymentId, viewer, ct)` — previously dead code, unused since #2434 — is that read: it re-fetches the `Payment` aggregate directly (never the window batch `GetInWindowAsync` uses) and, only for a CRM-kind payer with a live, non-erased CRM record, resolves `ClientId`/phone/email. **The feed row and the detail sheet resolve the client independently; only the sheet's fetch is widened** — `GetInWindowAsync`/`PaymentsFeedSource.ToDto` are untouched, so nothing about the row itself changes. No skeleton: the hero already rendered from the feed row on open, and the reach row simply appears once the fetch resolves (same auto-load-no-key shape as `EventDetail`'s roster, #3298). Component-canon §6b's "no loading/error state" line is amended to name this component's one exception rather than staying silently wrong.
- **A `PlatformActor`-kind payer, an unresolvable client, or an erased one all degrade the same way an absent phone/email does: omit, never a broken link.** `Payment.ClientId` is a discriminated `PaymentClientId` (`PaymentClientKind.CrmClient | PlatformActor`, #4638) — only the CRM-client space has a CRM card to link to, so a `PlatformActor`-kind payment renders no reach row at all, the same as a payer CRM cannot resolve.
- **Disclosure-audit control, discharged (#3128/#6142).** Showing a client's phone/email on a second surface (the first being `EventDetail`'s roster, #3111) trips the trigger `docs/architecture/privacy-and-compliance.md` → *Deferred Controls* recorded for exactly this: "a second contact surface cannot be added without it." `FlowOS.Modules.Compliance` (new module) now records `(tenant, viewer, subject, disclosed_at)` at the point of disclosure — inside `HostPaymentClient.GetAsync` for this surface, inside `SignUpListClient.GetAsync` for `EventDetail`'s — once per successful resolution, never on a refusal, never keyed on the client shown (so the record survives that client's own erasure). See the Deferred Controls entry for the mechanism's own rules.

## Discrepancies / backlog

- **What was paid for is not linked yet (#6317 scope note).** The owner's ask on #6317 included a link from the sheet to the class / order / membership the payment settles. `Payment.Kind` is a `SettlementKind` (charge · cash · comp · write-off · credit), **not** what was bought — the subject lives on the `Order` (`Order.CurrentSubjectRef`, ADR-0017), which neither `PaymentDto` nor `HostPaymentView` carries. Linking it is a read-model change plus a subject-ref → surface resolver, filed as its own issue rather than folded into a markup fix. The **description** sub-line in the hero is still the only "what for" on this sheet.
- **The provider-facing reference (`ProviderOrderRef`) is not shown.** It is an opaque string the provider matches callbacks on, not something a host reads; a reconciliation view that needs it is a separate surface, not a line on this sheet (#6317 — «no raw technical values»).

- ~~**The row's context line shows a raw status.** `PaymentFeedItem` maps the payment status into `FlowCard`'s studio slot, so «Оплати» rows read a literal untranslated `Pending`. Tracked as **#2440**.~~ **RESOLVED (#2440)** — the status now goes through `PaymentStatusFormatter.Localize(...)` (`src/Web/FlowOS.Web/Payments/PaymentFeedItem.cs:24` → `PaymentStatusFormatter.cs:7-15`), so `Pending` renders as «Очікує». This spec was written today and this bullet rotted within the hour — which is precisely why every verdict in this sweep cites code, never another doc. (canon-rot sweep #2460)

- **DECISION (#6142, owner ruling 2026-09-24, relayed in team chat) — the #5698 "deliberately face-less" ruling is reversed, but scoped to THIS component only.** #5698 held that `Payment`/`Debt`/`Credit` feed rows stay face-less because their subject is the settlement RECORD, not an identifiable payer — and that still stands for the **feed row** (`PaymentFeedItem`, `PaymentsFeedSource.ToDto`'s `ClientId: Guid.Empty` is unchanged, still cited by `PaymentFeedItem.cs`'s own `#5698` comment). What #6142 adds is a client identity **on the detail sheet's own read path alone** (`HostPaymentClient.GetAsync`, see *Behaviour notes* above) — the sheet resolves the payer independently of the row, and the row's own comment ("Payment.ClientId is a placeholder Guid.Empty in this view for exactly that reason") is still literally true of the row. Read `PaymentFeedItem.cs`'s `#5698` comment as scoped to the FEED ROW going forward, not to this component.
