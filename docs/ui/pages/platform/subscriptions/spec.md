# Subscription ledger, comp & detail (`/platform/subscriptions`) — page spec

> **D37 (DEC-320, owner 2026-10-13):** one «відстрочка» of up to 7 days for PastDue and Suspended, with a reason; no refund yet.

| field | value |
|---|---|
| **Route** | `/platform/subscriptions` (the ledger) · `/platform/subscriptions/{Kind}/{SubjectId:guid}` — one subscription's invoice detail (#5983), `Kind` is `studio` or `practitioner` |
| **Page files** | `src/Web/FlowOS.Web/Components/Pages/Platform/Billing/SubscriptionsPage.razor` · `SubscriptionDetailPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page level check (`IPlatformRoleGate`), **never** `Host`. Not a route attribute; see *Required states*. **Support** opens the detail (DEC-138 §6/DEC-140 — widened from #5983's own blanket `PlatformAdmin` check); each operator action gates separately, at **Operator** (`IsAtLeastOperatorAsync`, added by #5985 alongside this page, its first caller) |
| **Archetype** | Tenant-Desktop — a ledger with one per-row action, flat divided rows; the detail is a record, same archetype as [`../studios/spec.md`](../studios/spec.md) → *Detail*. **Not a feed** (below). See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Board** | `canvas/PlatformSubs.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a; siblings: [`../privacy-requests/spec.md`](../privacy-requests/spec.md), [`../conversion-leads/spec.md`](../conversion-leads/spec.md)) |
| **Status** | spec-done — ledger (#4571/#4575/#5202) plus the invoice detail (#5983, parent #5967): invoices, payment method, dunning/in-flight-charge state, signing requests. **Operator actions on the detail (#5985/#6063, DEC-140): all seven built** — extend trial, retry a charge, stop/restart dunning, cancel (#5985), plus issuing an invoice and confirming settlement *scoped to the detail* (#6063) — each audited and notified via the outbox. Reactivate/Suspend are not built at all — DEC-140 still marks both *(proposal)* (below, *What's not here*) |

## Purpose

A `SubscriptionDiscount` is a percentage off a subject's **platform** subscription; 100% is a **comp** —
the subject keeps its Pro entitlement and the billing scheduler never contacts the acquirer for it
(`InitiateSubscriptionChargeHandler` short-circuits to `RecordCompedRenewal`). `GrantSubscriptionDiscount
Handler` (#4537) shipped tested and **callerless**: a comp could only be granted by a hand-written SQL
statement against the production database, which is the one thing [`AGENTS.md` → *Production*] forbids
outright. This page is that handler's caller.

It is deliberately a **ledger with an action**, not a form on its own: the question an operator actually
arrives with is «who is already comped, and on what grounds» — a form that only writes would let the same
partner be comped twice with two different reasons and show neither. The reason text is therefore shown on
the row, not stored and hidden, for the same purpose the privacy queue shows its resolution note: it is
what makes this an audit trail rather than a button.

**#5202 — the no-acquirer invoice-settlement path (ADR-0020, #5163) is also caught by this page.** `Issue
SubscriptionInvoiceHandler` and `ConfirmSubscriptionInvoiceSettlementHandler` shipped domain+application
only, **callerless** for the same reason a comp used to be: the operator who confirms a bank transfer
landed has no surface to do it from except a hand-written SQL statement. This is a **deliberate exception**
to the *No charge, refund, or status action* line in *Discrepancies* below, named here rather than silently
contradicting it: the acquirer path's status is driven by signed callbacks the platform must never
second-guess by hand, but the no-acquirer path has **no callback at all** — a human confirming settlement
*is* the mechanism (ADR-0020), not a bypass of one. So this page gains a second responsibility: issuing an
invoice (first-purchase or renewal) and confirming one settled, both scoped to `SubscriptionSubject` exactly
like the discount actions above.

## Why this is not a feed cell

Same reasoning as both siblings: `PlatformAdmin` is authorization, not a facet, so there is no shell in the
Стрічка ring to put this cell in (DEC-075).

## Component inventory

Canon vocabulary ([`../../../component-canon.md`](../../../component-canon.md)): **Header** · flat divided
rows · one plain action key per row · an inline **Form** under the acting row (§4a fields + a three-key
dock), the privacy queue's shape. No **Plate**, no card-fills, no filter pills, no Inspector, no table.

- **Header** — «Підписки» + a muted count line: «N підписок · M зі знижкою» + a page-level **«Виставити
  рахунок»** ghost key (#5202) that opens the invoice-issuing form (below). It sits in the header, not on a
  row, because issuing a first-purchase invoice has no existing row to attach to.
- **Two sections.** «Зі знижкою» first, then «Решта» — an operator comes to this screen about the comped
  set far more often than about the paying one, and the comped set is the one that costs money silently.
- **Flat divided rows**, hairline `--line` divider, no card border, no `flow-panel`.

### Row anatomy

```
[ Сінтез              ● Активна · до 12 вересня   100% · партнерська угода · безстроково   Зняти  Знижка ]
[ oksana@example.com  ● Пробний · до 3 вересня                                                    Знижка ]
[ Тиша (скасована)    ● Скасована · 4 серпня      50% · промо · ще 2 періоди                Зняти         ]
[ Готель Ромашка      ● Пробний · до 3 вересня    Рахунок №INV-2026-04 · 4800.00 UAH · очікує   Підтвердити Знижка ]
```

- **Subject label is load-bearing** — a studio renders its **name**, a practitioner their **email**, or
  their **profile name** when the account has no email (a phone-only sign-up, DEC-156; #12039). A
  subscription's subject is an opaque `(Kind, Guid)` by design (`SubscriptionSubject`), and a raw GUID on
  screen is both forbidden (page-canon §8) and useless: an operator cannot tell which studio they are
  comping from one. The label is resolved at the Web boundary — the tenant's name from the Platform
  module's own `ITenantRepository`, the practitioner's address from Identity, which only a Web class may
  read (#3142). Only a practitioner with no live account (none, or erased — DEC-303) goes unresolved; a
  live account with no email is not a deleted subject. A subject whose label cannot be resolved renders «(видалений суб'єкт)» in italic — the
  same italic-fallback treatment the privacy queue gives a deleted account — never the GUID.
- **Status is dot + text**, never colour alone: Пробний · Активна · Прострочена · Призупинена · Скасована.
- **Discount line** — «100% · <причина> · безстроково» or «… · ще N періодів». Absent, not empty, on a row
  without one.
- **Invoice line** (#5202) — «Рахунок №<reference> · <amount> UAH · очікує підтвердження» (`Money.ToDisplay`,
  the admin form — not the public `PublicPriceDisplay` «₴» shape, which this internal ledger has never
  used), present only while
  the subject carries an **Issued, unconfirmed** invoice. `Subscription.IssueInvoice` refuses a second open
  invoice (`platform.subscription.invoice_already_open`), so there is never more than one to show — no list,
  no history, just the one fact an operator needs: is there money in flight nobody has confirmed yet.
  Renders alongside the discount line (independent facts about the same subject), never in place of it.
- **«Договір» disclosure** (#4917) — a native `<details>` under the row, present only when the row's
  `AcceptedTerms` is non-empty. Collapsed by default: it is evidence an operator retrieves on demand
  («покажите договір з цим клієнтом»), not something every row needs open to be scanned. Expanded, it
  lists each accepted edition («Публічна оферта, ред. 3», «Політика повернень, ред. 1») and a meta line —
  «Прийнято <date> · замовлення <order_id>». **Absent, not «без акцепту», on a historical row** — a
  subscription created before #4890 (or by the grandfather backfill) has no acceptance to show, and that
  is an honest gap, not a defect this surface flags (see the Task's «Что НЕ входит»). No new route, no
  identifier the operator doesn't already have: the ledger row IS the identifier.
- **«Деталі» link (#5983)** — a plain-text ghost link, leftmost of the row's keys, to
  `/platform/subscriptions/{kind}/{subjectId}`. Present on every row whose subject resolved — discounted
  or not, cancelled or not, invoice-pending or not, since the invoice history, payment method and signing
  requests exist regardless of discount state; unlike the three actions below it is never gated on a
  mutation guard. **Absent, not disabled, on a «видалений суб'єкт» row** — its `href` would be the one
  place on this page a raw `SubjectId` reaches the markup, which page-canon §8 forbids outright; there is
  no substitute link to a page identified only by an id nobody can act on anyway. Opening it does not
  repeat this row's own read: the detail page runs its own audited query (below).
- **Up to three row actions, each gated on the guard of the method it calls** — the guards are not the same
  one, so the keys do not share a predicate:
  - **«Знижка»** opens the inline form. A **Cancelled** row has no «Знижка» key at all: `GrantDiscount`
    refuses that status (`platform.subscription.invalid_transition`), and offering an action that can only
    fail is the #2520 defect.
  - **«Зняти»** (#4575) appears on **every row that carries a discount, cancelled included**.
    `Subscription.RemoveDiscount` guards on the discount's presence
    (`platform.subscription.no_discount_to_remove`) and **not** on status — and a lingering comp on a
    subject that has already left is precisely the row an operator needs to be able to clear. A row with
    no discount has no «Зняти» key: same #2520 rule, read off the other guard.
  - **«Підтвердити»** (#5202) appears only on a row carrying the invoice line above — gated on the invoice
    being present, exactly the #2520 rule read off `ConfirmInvoiceSettlement`'s own guard
    (`platform.subscription.invoice_not_found` is otherwise unreachable from this surface). It is the
    **take-weighted key** — confirming settlement is the money-moving act this whole page exists to gate —
    so it sits rightmost of all three, further right than «Знижка».
  - Order is **«Зняти» · «Знижка» · «Підтвердити»**: the destructive key stays leftmost, away from the
    thumb's default landing spot, and the take-weighted key stays rightmost, at the end of the row's
    reading flow.

### Inline form (per row) — «Знижка»

Opens under its own row, not as a dialog — the operator is comparing this subject against the rest of the
ledger, and taking the list away to type three fields is the wrong trade (privacy queue, same call).

- **Відсоток** — 1–100, `inputmode="numeric"`. Prefilled `100`: the comp is the case this surface exists
  for, and a partner rate is the rarer one.
- **Причина** — free text, required by the domain (`platform.subscription.discount_reason_required`) and
  shown on the row afterwards.
- **Періодів** — optional; empty means indefinite, which is what a related-party comp is. Stated in help
  text, because "leave blank for forever" is not guessable.
- **Dock: «Скасувати» · «Надати»** (primary). Both disabled while the mutation is in flight.

**Replacing, not stacking.** `GrantDiscount` overwrites any existing discount. On a row that already has
one the form says so («Замінить чинну знижку») — the aggregate is the authority and the surface must not
imply an add.

### Inline confirm (per row) — «Зняти»

Opens in the same place as the form, under its own row, and never as a dialog — the two row actions must
not answer in two different places. It is a **confirm, not a form**: `RemoveSubscriptionDiscountCommand`
takes nothing but the subject, so there is nothing to type.

- **Copy names the resource and the consequence** (component-canon §4): «Зняти знижку 100% · партнерська
  угода?» and, under it, «Причина не зберігається — щоб повернути знижку, її доведеться надати заново.»
  That second line is why this action gets a confirm at all while granting does not: a grant can be
  amended by another grant, but a removal discards the reason text that made the row an audit record.
- **Dock: «Скасувати» · «Зняти знижку»**, the confirm key in `--ouchre-ink` (component-canon §4a's danger
  ink, the text-safe twin — #3590), **not** the take fill. The take fill means «this is the move you came
  for»; here it is the escape that is.
- Both keys disabled while the mutation is in flight; opening one row's action closes any other row's.
- **Failure** — the domain key, localized, inside the confirm, above its dock, for the same off-screen
  reason the grant form's refusal is inside the form. `platform.subscription.no_discount_to_remove` is
  reachable in exactly one way here — two operators on the same row — and reads as such rather than as a
  generic error.
- **After removing**, the row re-renders without its discount line and moves out of «Зі знижкою» on the
  next load. No toast, same reason: the line *disappearing* is the feedback, where the operator is looking.

### Inline confirm (per row) — «Підтвердити» (#5202)

Same place as the two forms above, under its own row, never a dialog. A **confirm, not a form** —
`ConfirmSubscriptionInvoiceSettlementCommand` takes the subject and the invoice id, both already known from
the row; there is nothing to type. **`ConfirmedBy` is never a field on this confirm** — it is read from the
signed-in operator's own identity (`AuthenticationState.User.Identity.Name`, the same source
`PrivacyRequestsPage` resolves its `_operator` from) at the moment of submission, per #5163's own comment:
the authorization boundary lives at the caller, and a text field the operator could edit would defeat the
one property that makes this an attestation rather than a note.

- **Copy names the resource, not a consequence** — «Підтвердити надходження оплати за рахунком
  №<reference>, <amount> UAH?» There is no destructive consequence to warn about (unlike «Зняти»): confirming
  activates or renews the subscription, which is the point of the whole ledger entry existing.
- **Dock: «Скасувати» · «Підтвердити»** (primary, the take fill) — this key IS "the move you came for", the
  mirror image of «Зняти»'s confirm.
- Both keys disabled while the mutation is in flight; opening this closes any other row's open form/confirm
  (same single-open-row rule as the other two actions).
- **Failure** — the domain key, localized, inside the confirm, above its dock. `platform.subscription
  .invoice_already_confirmed` is reachable in exactly one way here (two operators on the same invoice) and
  `platform.subscription.cancelled_subscription_requires_resubscription` when the subject cancelled between
  the invoice being issued and this confirm.
- **After confirming**, the row re-renders without its invoice line, its status/date updated to reflect the
  activation or renewal. No toast, same reason as the other two actions: the invoice line disappearing and
  the status line changing together ARE the feedback.

## Issuing an invoice — page-level «Виставити рахунок» (#5202)

The header key opens an inline form **below the header**, not attached to any row — issuing a
**first-purchase** invoice has no existing row to open under, and a **renewal** invoice's subject already
appears in the ledger but the form is the same either way (`IssueSubscriptionInvoiceCommand` branches on
whether the subject already has a subscription; the page does not need to know which case it is in).

- **Суб'єкт** — a kind picker (`OptionPicker`, two segments: Студія / Практик) plus a **subject id** field. This is the same trade-off
  the *No subject search* backlog item below already accepts for the whole ledger: with no studio/practitioner
  directory surfaced anywhere in the admin product yet, the operator supplies the id from the same
  out-of-band channel (support ticket, sales conversation) that told them a bank transfer is coming. Not
  solved here — naming it, not silently working around it, per this canon's own *No subject search* stance.
- **Період** — a period picker (`OptionPicker`, three segments: Місяць / Півроку / Рік; D47-L1, #7662 — no native `<select>`), same vocabulary as pricing.
- **Референс** — free text, the operator's own accounting-document number; required by the domain
  (`platform.subscription.invoice_reference_required`).
- **No terms-editions field.** The command requires the accepted-terms editions to match exactly what is
  currently in force (`ShowsExactly`, #4890's disclosure-must-match-evidence rule) — the operator did not
  show the subject anything, a bank-transfer conversation did, so this page resolves the in-force editions
  itself (`ISubscriptionBillingClient`-style `GetTermsInForceAsync`) and sends exactly that set. A subject
  buying its first Pro seat while no offer is published fails with
  `platform.subscription.terms_not_published`, surfaced the same way as any other domain refusal here.
- **Dock: «Скасувати» · «Виставити»** (primary). Both disabled while the mutation is in flight.
- **After issuing**, the form closes and the ledger reloads: a renewal subject's row now carries the invoice
  line above; a first-purchase subject appears as a new row (a bridge trial, per `IssueSubscriptionInvoice
  Handler`'s own comment) carrying it. No toast, same reason as every other mutation here — the invoice line
  appearing on the (possibly new) row is the feedback.
- **Failure** — the domain key, localized, inside this form, above its dock — same placement rule as the
  discount form, for the same off-screen reason.

## Detail (`/platform/subscriptions/{Kind}/{SubjectId}`) — #5983

An operator answering «why was I charged / suspended» today has only the ledger row's one-line state. The
data exists on the aggregate and its siblings — `SubscriptionInvoice`, `BillingPaymentMethod`,
`DunningAttempt`/`NextChargeAt`, `DocumentSigningRequest` — this route is where it is shown.

Header: back link to the ledger, the subject label (same resolution and same «(видалений суб'єкт)» fallback
as the ledger row), the status pill. Then sections, each a heading over plain rows, each **fetched from the
Platform module's own read** — unlike the studio detail, nothing here composes another module, so it is one
query, not several:

| Section | Facts, in words |
|---|---|
| **Рахунки** | every `SubscriptionInvoice` (#5163/#5202): reference, amount, period, issued date, status (`Виставлено` / `Підтверджено`), and — once confirmed — who and when |
| **Спосіб оплати** | the card-on-file, if `Subscription.PaymentMethodId` is set: provider, brand + last4 (`CardDisplay`), active/revoked, saved date. **Never** the token or its hash |
| **Нарахування** | `DunningAttempt` (0 means no failure recorded) and `NextChargeAt`; while a charge is in flight (`ChargeInitiatedAt` set), the in-flight marker and the **last recorded callback for that order**, if any — see *Discrepancies* for why this is not a callback history |
| **Підписання документів** | every `DocumentSigningRequest` for this subscription: kind (licence / period act), status, requested date, and — Signed/VerificationFailed/Expired/Cancelled — the finalized date. **Never** the signature proof or the signer's tax id |

- **Unknown is not a claim, per section** — same rule as the studio detail: a section whose read failed
  says «Не вдалося отримати» with a retry, never an empty or healthy state.
- **Invoices, signing requests: capped and says so.** Both lists are bounded (`InvoiceCap` / `SigningCap`,
  100 each — the same DEC-093 "one paid tier, small subject count" reasoning the ledger's own 200-row bound
  rests on) and read «показано N з M» whenever the bound cut the list, never a silently truncated total.
- **No credential anywhere on this page** — the card token, the webhook secret and the signature proof
  bytes are never queried by this read, so there is nothing here to leak even by a future rendering mistake.
- **No subscription found** — a `(Kind, SubjectId)` that resolves to nothing: «Підписку не знайдено», a
  link to the ledger. Writes no audit entry — nothing was opened.

### Behaviour — Detail

- **Data** — one query, `GetSubscriptionForOperatorQuery(Operator, SubjectKind, SubjectId)`
  (`Platform.Application.PlatformAdmin`), composing `ISubscriptionRepository.FindBySubjectAsync`,
  `IBillingPaymentMethodRepository.FindByIdAsync` (by `Subscription.PaymentMethodId`),
  `IDocumentSigningRequestRepository.ListBySubscriptionIdAsync` and, only while a charge is in flight,
  `IBillingCallbackLog.FindLatestByOrderIdAsync`. All four are the Platform module's own aggregates — this
  read composes nothing from another module, unlike the studio detail (ADR-0022 §3 still applies: it is the
  reason the query lives under `Application/PlatformAdmin/` rather than beside `ListSubscriptionsQuery`).
- **Client** — `ISubscriptionAdminClient.GetDetailAsync`, same per-call `IServiceScopeFactory` child scope
  as every other method on that client (ADR-0014, #2453). The subject label is resolved the same way the
  ledger resolves it (`ITenantRepository` for a studio, `IActorAddressResolver` for a practitioner).
- **Audit** — opening the detail writes exactly one `platform.subscriptions.open` entry
  (`OperatorAuditSubjectKind.Subscription`), after every read has succeeded and before the data is returned
  — the same fail-closed shape as `platform.studios.open`. A subject that resolves to nothing writes no
  entry. Section reads inside the composed query write no entry of their own, for the same reason the
  Telegram/Payments/Integrations studio sections don't: one opening, one entry.
- **Responsive** — one column at every width, same breakpoint and hit-area rules as the ledger.

## Operator actions on the detail — #5985, DEC-140

DEC-140 gives an operator seven actions on a `Subscription`, gated on **the subject's favour**: six an
Operator may take without being asked, one only on the subject's own written request, and one (settlement
confirmation) reserved to Admin. **Non-payment is never an operator action** — a lapse is the automatic
dunning's own `Suspend`, and nothing here reaches it. Every action **requires a reason** (Confirm settlement's
reason is the payment reference it already carries, not a new field) and **notifies the subject** — the
notice is part of the action, not a follow-up (DEC-140 item 10). **Reactivate and Suspend are not part of
this task** — DEC-140 still marks them *(proposal, see 6 / see 8)*, undecided; see *What's not here* below.

**An operator's suspension is not paid off (DEC-415, #12386).** Confirming an invoice of such a subscription is refused in the
existing error slot (ledger and detail) and the invoice stays open: grant Pro, then remove the discount, then confirm.

### Role gate — a level, not a flag (DEC-138 §6, DEC-140)

Each action below gates at the **lowest** role that may take it (DEC-140's table), using the graded
hierarchy `Owner ⊇ Admin ⊇ Operator ⊇ Support` (DEC-138 §1) — `AuthorizationPolicies.PlatformSupport` /
`.PlatformOperator` / `.PlatformAdmin` / `.PlatformOwner` already exist (`FlowOSAuthorizationPolicies`,
built for #5977/#6009). **`IPlatformRoleGate` now exists too** (`Security/PlatformRoleGate.cs`, shipped by
#5990 — the metrics page, the first surface to read a graded level rather than the flat Admin-only check):
`IsAtLeastSupportAsync` / `IsAtLeastAdminAsync`. This page's own Support-level *read* widening (the Auth
line above) reuses that gate directly. **It has no `IsAtLeastOperatorAsync` yet** — every action below
except Confirm settlement gates at Operator, one level `IPlatformRoleGate` does not expose, so #5985 adds
that method to the existing gate rather than building a parallel one (#2520's rule, read the other way: a
key whose gate does not yet exist is not offered before the gate does, but the gate itself is a small
addition to a primitive #5990 already established, not a new one).

### The confirmation sheet — one shape, all six mutations

Every action below opens the **same** sheet shape the studio's status actions use
([`../studios/spec.md`](../studios/spec.md) → *Status actions*, §4): a bottom sheet on a phone, a centred
dialog ≤ 640px from tablet up. Being a route-level modal, not an inline row form, at most one is ever open —
there is no second row to compete with. Contents, in order:

1. **The action's name and the subject** — «Продовжити пробний період: Сінтез?» — same resource-naming rule
   as every confirm on this page and its siblings.
2. **What changes, in words** — stated only for what the command actually does (§4's rule against a
   consequence the code does not produce); see each action below.
3. **Причина** — a §4a line-field, required, ≥ 10 characters after trimming, for every action except
   «Підтвердити» (below). Stored in the operator audit entry, same as every other reason on this surface.
4. **Notify line** — «Суб'єкта буде повідомлено» under the reason field. **Not** the users-page pattern of
   quoting the exact message and naming the channel: that preview is synchronous (`IAccountLockNotifier`
   resolves and sends inline, so the sheet can show what it is about to do). This surface's notice is the
   domain event the action itself raises, delivered later by the outbox to whichever of email/Telegram/
   in-app actually reaches the subject (`SubscriptionSubjectNotificationHandler`, #4631's own multi-channel
   fan-out) — there is no single resolved channel at confirm-time to preview, and pretending one exists
   would show a channel that might not be the one that ends up delivering it.
5. **One primary key** and «Скасувати». Ink follows what the action does **to the subject's access**, not
   who benefits: extending, retrying, invoicing, stopping/restarting dunning and confirming settlement all
   **give or restore** something, so their primary is take-coloured, same as «Підтвердити»/«Надати» elsewhere
   on this page. **Cancel ends paid access** regardless of who asked for it, so its primary is `--ouchre-ink`
   (component-canon §4a), matching «Зняти»/«Деактивувати» rather than «Відновити». Never pre-focused, never
   the reason field's Enter default; disabled until the form is complete and while the mutation is in flight.
- **Failure** — the domain key, localized, inside the sheet, above its dock — same placement rule as every
  other mutation on this page.

### Продовжити пробний період (Extend trial)

Shown beside the status pill, **only** while `Status` is `Trialing`, **the trial has never been
extended** **and no charge is in flight** (#12405: the domain refuses with
`platform.subscription.charge_already_in_flight`, so the first charge's failure can still end the trial) — DEC-140 allows this exactly once, enforced in the domain, not only by hiding the key once used
(a second attempt must fail server-side too). «Extend» copy: «Пробний період буде продовжено на N днів (до
14).» — a bounded numeric field, `inputmode="numeric"`, max 14, no default (an operator states how many days
the request actually needs, not always the ceiling). Notify copy: «Ваш пробний період продовжено до
<date>.» Once used, the key disappears — not disabled — for the same «Зняти»-style honesty about a key the
domain will now refuse.

### Відстрочка до 7 днів (Grace, DEC-320, #7583)

The successor of DEC-140's refund idea, drawn on the board `PlatformSubs` («Відстрочка до 7 днів» beside «Повторити списання»).
Shown at Operator+ **only** while the subscription is behind on payment — `PastDue`, or `Suspended` by dunning — **and the case
has not had its grace** (`GraceGrantedInCase`), and never for an operator's own suspension (`SuspendedByOperator`: a grant lifts
that, waiting does not). «Once per case» is enforced in the domain (`platform.subscription.grace_already_granted`), the key only
mirrors it. The sheet asks for the days (1–7, `max` 7, no default) and the mandatory reason; the entry goes to the Audit with the
reason (`platform.subscriptions.grace_grant`). While it runs a `Suspended` subscription grants Pro again and a `PastDue` one's next
retry waits for it. A row «Відстрочка» in **Нарахування** says «відстрочки не було», «відстрочка до 15 жовтня» while it runs and
«відстрочка була до 10 жовтня» once it lapsed (the date is kept so the page can say it was given); under it «одна на випадок
несплати · до 7 днів». The subject gets a letter with the days and the date (`SubscriptionGraceGrantedNotificationHandler`,
template `platform.subscription.grace_granted`: «Вам надано відстрочку оплати FlowOS на N дн., до <date>»), so the sheet carries the usual
«Суб'єкта буде повідомлено» line. **Not built yet:** the line «відстрочка до …» in the space's settings (no board draws it); no refund is offered.

### Скасувати (Cancel)

Shown beside the status pill on every subscription that is not already `Cancelled`, **regardless of role**
visibility rules elsewhere on this page — DEC-140 does not gate it on a precondition beyond the subject
having asked, which this surface cannot itself verify; the **reason field must cite the request** («Причина
(зі згадкою про звернення суб'єкта)» as its label — a hint, not a domain-enforced shape) and the sheet states
this is **not immediate**: «Підписка стане недоступною в кінці поточного оплаченого періоду
(`ScheduleCancellation`, ніколи одразу).» matching the public offer's own «Розірвання договору» clause
(DEC-140's own cross-check). Notify copy: «Вашу підписку буде скасовано з <period end date>; доступ
триватиме до цієї дати.»

### Повторити списання (Retry a charge)

Shown in **Нарахування**, **only** while no charge is currently in flight (`ChargeInitiatedAt` unset) —
`platform.subscription.charge_already_pending` is otherwise reachable in exactly the way #5202's siblings
already avoid it (the #2520 rule, read off the same guard). Copy: «Спробувати списати кошти повторно?» — no
further consequence line; a retry either succeeds (the existing callback path updates the section) or fails
the same way any charge attempt does. Notify copy: «Ми повторно спробували списати кошти за вашою
підпискою.» — sent regardless of outcome, since the callback, not this action, carries the result.

### Списання без відповіді (#12379, board `PlatformSubsChargeStuck`)

A charge in flight for **24 hours** with no answer from the acquirer (`SubscriptionOperatorActionRules.IsChargeUnanswered`):

- the ledger row adds «списання без відповіді з {day}»;
- **Нарахування** shows the panel: when and what was charged, the saved card, that no answer arrived, our order number
  (what to search for in the acquirer's cabinet), and a link to the cabinet.

**Admin only:** a reason (at least 10 characters) and two keys. «Списання пройшло» applies the order as a success; «Не пройшло»
applies it as a failure, so a renewal enters normal dunning and a first charge after the trial ends Pro with no further attempt.
Both are audited. The keys act on the order shown on screen: `platform.subscription.charge_changed` if that charge is no longer
in flight, `platform.subscription.charge_still_awaited` below 24 hours.

A success from the bank arriving after «Списання пройшло» grants nothing again. A success arriving after «Не пройшло» is still
applied for a renewal (the money was taken); for a first charge after the trial it is recorded as unapplied. The warning under
the effect text says what the next attempt costs.

**Not stored:** the amount of a charge in flight, so the panel does not show one.

### Зупинити / Відновити стягнення (Stop / restart dunning)

Mutually exclusive, in **Нарахування**: «Зупинити стягнення» while dunning is in progress and not already
operator-stopped; «Відновити стягнення» only after an operator stop (DEC-140 items 2, 5). This needs a new
observable fact on the section — whether the current dunning is **operator-held**, distinct from merely
`DunningAttempt > 0` — since today's read has no such flag; adding it is #5985's own domain work, not
assumed built here. **Stop** copy: «Наступні спроби списання буде призупинено; доступ не зміниться, доки
підписку не буде скасовано за запитом суб'єкта.» **Restart** copy: «Стягнення відновиться з того самого
кроку (спроба №<DunningAttempt>) — лічильник не скидається» (DEC-140 item 5: no reset). Notify copy mirrors
each: «Стягнення платежів за вашою підпискою призупинено.» / «Стягнення платежів за вашою підпискою
відновлено.»

### Виставити рахунок — scoped (Create an invoice, from the detail)

Same form as the ledger's page-level «Виставити рахунок» (above, *Issuing an invoice*), opened from
**Рахунки** on this page instead of the header — **with the subject already known**, so the
**Суб'єкт** kind/id fields are dropped; everything else (Період, Референс, the resolved-terms behaviour, the
failure placement) is identical. This is the same `IssueSubscriptionInvoiceCommand`, not a second command:
the detail route supplies the subject the ledger form has to ask for, which is also why the ledger's *No
subject search* backlog note (below) does not apply here. **Operator**-gated, same as the five #5985
actions above it — not Admin: only confirming settlement is gated a level higher.

### Підтвердити — from the detail (Confirm invoice settlement)

Same confirm as the ledger row's «Підтвердити» (above, *Inline confirm (per row) — «Підтвердити»*), reachable
here too whenever **Рахунки** shows a pending invoice — an operator working from the detail does not have
to go back to the ledger to close out the one invoice they are already looking at. Uses the same
confirmation-sheet shape as the other six mutations on this page, with its reason field omitted (below,
*The confirmation sheet*): the invoice reference already typed at issuing time is DEC-140's "reason" for
this action, exactly as the ledger row already implements it. **The notification this action owes the
subject (DEC-140 item 10) was never deferred** — `ConfirmSubscriptionInvoiceSettlementHandler` already
raises `SubscriptionInvoiceSettlementConfirmed`, and #5985 shipped its outbox consumer regardless of which
surface triggers the confirm, so confirming from the ledger already notified before this entry point
existed. **Admin only** (DEC-140): the one action on this page gated above Operator.

### What's not here — Reactivate and Suspend (DEC-140 items 6, 8)

DEC-140's own table still marks **Reactivate** and **Suspend** *(proposal)* — undecided, not silently
deferred. Building either now would be inventing a requirement (AGENTS.md → *Architecture Rules*: "raise
open questions instead"). Concretely, until the owner resolves them:

- No **«Відновити»** key exists on this page for an operator-suspended subscription — the studio-suspension
  precedent (`../studios/spec.md`) does not transfer, because DEC-140 item 6 is explicit that a subscription
  reactivate must **not** be a free-Pro switch for a non-paying lapse, and that boundary is exactly what is
  still open.
- No operator **«Призупинити»** exists either — DEC-140 item 8's open question (does the request end access
  immediately, forfeiting the rest of a paid period, or is that request actually a Cancel) has to be answered
  before a key can be built that does the right one of the two.
- Re-check this section against `docs/domain/decision-log.md` → DEC-140 before starting either — a status
  change there resolves the block without needing a new spec pass.

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` — page-canon §8.

- **empty** — no subscriptions exist at all (a fresh platform). «Ще немає жодної підписки». **No call to
  action inside the empty state itself** — the header's «Виставити рахунок» key is already the operator's
  way to create the first row (#5202), so the empty state does not repeat it as a second, redundant entry
  point.
- **mutation failure** — the domain's dot-namespaced key, localized, **inside the form**, above its dock;
  the form keeps what was typed so the operator can fix the percent rather than retype the reason. Not at
  the top of the page: a row opened far down a 200-row ledger would put the refusal off-screen, and the
  form would simply appear to do nothing.
- **error** — a failed READ is distinct from `empty`, and the empty copy is suppressed while it shows.
  Both leave the list with no rows, and «Ще немає жодної підписки» is then a false statement made to the
  one person who would act on it.
- **permission-denied** — a signed-in Host reaching the route. Same reasoning and same back-link as both
  siblings: the platform, not the studio, owns these subscriptions — and a Host who could comp their own
  studio's subscription is the authorization twin of the missing `TenantId` (DEC-075).

  Same router reasoning: `[Authorize]` + an in-page `IPlatformAdminGate` check in `OnInitializedAsync`,
  not a route-level policy — a failing `[Authorize(Policy = …)]` falls through to `/error/403` before this
  state can render.
- **detail: unknown subscription** — «Підписку не знайдено», a link back to the ledger. No audit entry.
- **detail: section failed** — «Не вдалося отримати» with a retry, per section (above).
- **detail: action below the operator's role** (#5985) — the key is **absent**, not disabled, same rule as
  every other role-gated key on this page (*Status actions*, `../studios/spec.md`): a permission the operator
  does not hold is not a state of the subscription. A Support-level operator therefore sees the detail with
  no action keys at all, which is a valid, intended `ready` state — not `permission-denied` (that state is
  for a Host, who cannot open the route at all).

## Behaviour

- **Data** — `ListSubscriptionsQuery`, one page, no pagination, bounded at 200. FlowOS sells one paid tier
  to a subject count that is small by construction (DEC-093); when it is not, that bound is where
  pagination gets added, not a filter row bolted on now. The same query now carries each row's
  `AcceptedTerms`/`TermsAcceptedAt`/`TermsAcceptanceOrderId` (#4890's evidence, #4917's reader) — an owned
  collection on `Subscription`, loaded with the aggregate, no second query.
- **The bound announces itself.** The rows it drops are the oldest-**started** ones, which is exactly
  where a long-standing partner comp lives — so the count line ends «показано перші 200, є ще» rather
  than reporting the truncated count as the total. A silent cap on this surface contradicts its own
  argument: a comp nobody can see is a cost nobody can stop.
- **Sort** — discounted rows first (by percent desc, then label), then the rest by label. Not by date: the
  question is «хто зараз на знижці», which no date answers.
- **Responsive** — one column at every width; the discount line drops under the label below 640px. Action
  keys are ≥44px hit areas. **Below 640px the keys take their own line under the row's text** — with the
  second key (#4575) the label was left too little width, and at 390px a studio name broke across three
  lines while the status line split mid-date. A single key did not need this; the rule arrives with the
  second one.
- **After granting**, the row re-renders in place with its new discount line and moves into «Зі знижкою» on
  the next load. No toast: the line appearing *is* the feedback, and it is where the operator is looking.

## Discrepancies / backlog

- **No subject search.** With the ledger bounded at 200 rows the browser's own find is enough; a search
  field would be the first piece of a management console this surface should not become. The same gap is
  why «Виставити рахунок» (#5202) takes a raw subject id rather than a name lookup — there is no directory
  anywhere in the admin product yet to search against.
- **No *unilateral* status action for the acquirer path.** Everything about an acquirer-backed subscription's
  *status* is still the billing lifecycle's own (scheduler, signed callbacks): no operator key sets `Active`,
  `Suspended` or a charge outcome by hand, ever — that would compete with, and could contradict, signed
  evidence. **This line narrowed with DEC-140 (#5985), not disappeared**: retrying a charge, stopping or
  restarting dunning, and scheduling a cancellation do not set status themselves — they ask the *existing*
  lifecycle (a new attempt, a paused/resumed retry schedule, a future scheduled transition) to run, the same
  way the acquirer's own signed callback would. The no-acquirer invoice path (#5202) remains the one place an
  operator's own act *is* the mechanism (ADR-0020), because it alone has no callback to compete with.
- **Reactivate and Suspend are open, not omitted.** DEC-140 items 6 and 8 mark both *(proposal)* — see
  *Operator actions* → *What's not here* above for why neither is spec'd, let alone built, until the owner
  resolves them.
- **No billing-callback history on the detail (#5983).** `ProcessedBillingCallback` is a bare
  `(order_id, status)` idempotency ledger (#3180d) with **no subject or subscription key at all** — it
  exists to make a replayed webhook a no-op, not to be read back per subscription. `Subscription` itself
  keeps only the **current** in-flight order id (`PendingChargeOrderId`, cleared once resolved); no earlier
  order id survives anywhere. So «Нарахування» can show the **last recorded callback for the order in
  flight right now**, and nothing earlier — a callback history is unreachable and not built from today's
  data. Building one starts with Billing recording a subject-keyed callback log, not with this page.

## Operator Pro: «Видати Pro» and «Призупинити Pro» (DEC-415, #10646)

The two actions DEC-140 left as a proposal, now ratified as **one reasoned, audited action each**, Admin only (Support sees no key).

- **«Видати Pro»** — a ghost key in the page header beside «Виставити рахунок» (a subject may have no row) and on a row whose status is not Active-and-comped. It opens the same inline form the invoice flow uses: **Суб'єкт** (studio or teacher, the same subject fields), **Причина** (mandatory, goes to the Audit, DEC-306), **Скільки періодів** (optional number of months; empty = until suspended). Submitting creates or reactivates the subscription with a full comp.
- **«Призупинити Pro»** — a plain key on a row that holds Pro (Пробний · Активна · Прострочена), with a mandatory **Причина**; the row becomes «Призупинена», the comp record stays.
- **The list:** a comped row keeps the line «100% · <причина> · безстроково | до <date>»; a row granted by hand reads «видано оператором» in the same line so a partner comp and an operator grant are told apart.
- **Errors in words, in the form:** `platform.subscription.already_granted` («Pro уже видано»), `platform.subscription.invalid_transition`, a missing reason. No raw ids on screen (page-canon §8).
- **Built (#10646 layer 3, behind `Release.Platform.OperatorPro`, Admin only):** the header key «Видати Pro» with the form on the ledger — the subject found by NAME (a studio or a teacher, through the operator directories; no raw id), Причина, Скільки періодів; on the detail of a subject, «Призупинити Pro» (Trialing · Active · PastDue) and «Видати Pro» (Trialing · Suspended · Cancelled) open the existing action sheet, the grant carrying the optional periods. Where the live screen differs from the boards below (the existing ledger and its sheets are not the desktop panel the boards draw) the divergence is a layer of #10655, not drawn over here.
- **Boards** (drawn 17.11, awaiting the owner's approval in the docs PR; the UI layer follows the merge): `PlatformSubsProGrant` (header key «Видати Pro», the form), `PlatformSubsProSuspend` (the card of a granted row with the mandatory Причина and «Призупинити Pro»), `PlatformSubsProSuspended` (the row reads «призупинена», the card offers «Видати Pro» again).

