# SubscriptionSettingsBody — spec

| field | value |
|---|---|
| **Type** | `SubscriptionSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/SubscriptionSettingsBody.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §1.3 (lines, not cards) · §4 (status line — dot + text, never a filled pill) · §4a (editing surface — settings, no dock) · §6a (assist row for a forward-nav action) |
| **Page canon** | [`../../page-canon.md`](../../page-canon.md) §75 · §76 (platform billing, distinct payment context from the acquiring «Платіжна система»). **Host surface updated #7064:** «Підписка і тарифи» is its own category (`teacher-subscription` / `space-subscription`) in [`../../pages/settings/spec.md`](../../pages/settings/spec.md), available to the Host **and** the independent teacher; «Налаштування платежів» is a separate category. Between #6953 and #7064 the two were accordion sections of one «Білінг» body (`BillingSettingsBody`, deleted, reversed by the owner). The persistent tariffs link that body carried now sits at the end of this one. |
| **Vocabulary** | Settings *(drum-cell body — the «Підписка» category detail)* |
| **Эталон** | TRC-BILLING-001 → [`../../blueprints/billing-subscription-ux.md`](../../blueprints/billing-subscription-ux.md) |
| **Primitives** | status line (§4) · `AssistRow` (§6a) · line-rows (§1.3) |
| **Related** | [`../../pages/admin/settings/billing/plans/spec.md`](../../pages/admin/settings/billing/plans/spec.md) (`/admin/settings/billing/plans` — the upgrade destination, #3183; stays its own route) · [`../PaymentsSettingsBody/spec.md`](../PaymentsSettingsBody/spec.md) (the «Налаштування платежів» category) |
| **Board** | `canvas/Tariff.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Issue** | #3221 (3184a — read model + practitioner read-only «Підписка») · parent Feature #3184 · epic #3175 |
| **Status** | **shipped — practitioner (#3221) + Studio (#3231/3184b) reads, cancel action (#4482/3184c)** — both subjects. Mockup owner-approved (Danylo, 2026-07-22) for the read-only shape; the cancel link + inline confirm are new UI not yet in the mockup (flagged below). The «subscription» category rendered `SettingsStubBody` until 3184a/b. Renew needs no UI — it fires automatically from the webhook (#3180). Convert/fix/restore and undoing a scheduled cancellation remain unbuilt. **Documents-to-sign section (#5363) — built.** Start/Submit shipped ahead of this line being updated; Retry (decision §3, capped at 5) wired by #6038, unorphaning `RetrySigningHandler`. Mockup owner-approved (Danylo, 2026-09-21). Failure-reason copy mapping and the post-exhaustion support path remain open (spec § *Still open*). **Signer-identity form (#6084) — built.** Resolves the `SigningIdentity` capture gap DEC-144 named as this section's own "still open" item 1; unorphans `SetSignerIdentityHandler`. |

## Purpose

The **subscriber-facing subscription surface** — the detail rendered inside the §4a settings surface when the **«Підписка»** category is active. It is where a subject sees, and (later slices) manages, *their own* FlowOS Pro subscription: current plan, lifecycle state, next-renewal / trial-ends / active-until dates, the card-on-file safe-refs, and invoice history.

This body serves **both subjects** (never both at once). The **practitioner** instance (`/practitioner/settings` → «Підписка», independent practitioners only, page-canon §75; #3221) resolves the actor from the auth state. The **Studio** instance (`/admin/settings` → «Підписка»; #3231/3184b) is the same body passed the tenant subject via its `Tenant` parameter, **Host-gated by the admin area's existing `StudioStaff = RequireRole(Host)` policy** — no new policy (the earlier "needs a Host-only gate that does not exist" was wrong: `/admin/*` already requires the Host role). One body, two subjects (`SubscriptionSubject.Practitioner` / `.Studio`).

**Scope of 3184a/3184b — READ-ONLY; 3184c (#4482) adds ONE write action: cancel.** Convert-trial, fix-payment, restore, and reactivate/undo-a-scheduled-cancellation remain unbuilt — where a destination already exists (the #3183 plans page) the surface shows a forward-nav assist row; where it does not, the state is shown without a live action. The blueprint's *"the UI reflects state, it does not infer it"* (`billing-subscription-ux.md:39`) is the governing rule: every field here comes from server state, nothing is computed client-side from a payment result — including the cancel action itself, whose confirm click re-reads the view from `ISubscriptionBillingClient` rather than flipping local state.

**Cancellation is DEFERRED, not immediate (#4482).** `Subscription.ScheduleCancellation` keeps `Status` at `Trialing`/`Active` (full access continues) and only stops the next renewal charge; the terminal `Cancel()` is applied later by `SubscriptionBillingScheduler`'s finalize sweep once the current period/trial has actually ended. This matches the blueprint's own "active until \<date\>" contract (`billing-subscription-ux.md` § Renewals & Cancellations) — which the pre-4482 code had wired to the wrong state (see the Discrepancies section below).

## The two payment contexts — do not confuse

Page-canon §76 is the hard boundary: **«Підписка і тарифи»** is the studio's/practitioner's **FlowOS platform subscription** (studio→platform billing, this body). **«Налаштування платежів»** is the acquiring context (receiving client→studio payments — Monobank/LiqPay connect, payouts). They are two distinct payment contexts, never commingled (AGENTS.md · `saas-readiness.md`) — this body reads the **Platform** billing context only (`Subscription` + `BillingPaymentMethod` aggregates), never the Payments module's `StoredPaymentMethod`.

**#6953 co-located them, #7064 separated them again.** They were two ring tabs, then two accordion sections of one «Білінг» category (#6953), and are two categories again since #7064 — «Підписка і тарифи» (this body) and «Налаштування платежів» ([`../PaymentsSettingsBody/spec.md`](../PaymentsSettingsBody/spec.md)). The §76 boundary never moved: distinct aggregates, distinct bodies.

## The free product is the absence of a subscription

A subject with **no** `Subscription` row is not an error and not an empty billing account — it **is** the whole free/core product (`Subscription.cs:11`, entitlement gate #3179). The body's default state for such a subject is therefore an honest *"you are on the free plan"* line + a forward-nav to the Pro comparison (#3183), **not** a "no data" / error panel.

## Lifecycle states (billing-subscription-ux §Subscription Lifecycle)

Server-authoritative (`Subscription.Status` + the dates). Each state's read-only treatment in this slice, and the CTA that arrives in slice b:

| State | Shown | CTA |
|---|---|---|
| **(no row)** — free/core | «Без Pro · безкоштовно» status line, the weekly limits as bars, «З Pro — без ліміту» (→ *Weekly limits*) | dock key «Активувати Pro» → plans (destination exists) |
| **Trialing**, not cancel-requested | «Пробний період» + countdown to `TrialEndsAt` (relative, localized) | **cancel** (#4482, inline link → confirm) · convert/add-card unbuilt |
| **Active**, not cancel-requested | «Pro активна» + «наступне поновлення <date>» from `CurrentPeriodEndsAt` | **cancel** (#4482) |
| **Trialing/Active, cancel-requested** | «Активна до <date>» from `TrialEndsAt`/`CurrentPeriodEndsAt` — `Status` is UNCHANGED, this is `CancelRequested` on the read model, not a fourth status value | none (undoing the scheduled cancellation is unbuilt) |
| **Trialing/Active, the card can no longer be charged** (#12093, board `TariffNoCard`) | «Pro працює до <date>.», under «Спосіб оплати» «Картку не додано» and «Продовжіть Pro, щоб додати картку. Без неї Pro зупиниться <date>. Новий період почнеться того ж дня.», then «З Pro»; no renewal or conversion line — `EndsForLackOfCardAt` on the read model, not a status | **cancel** · dock key «Продовжити Pro» (a successful extension saves the new card) |
| **PastDue** | prominent `--ouchre` status banner «Оплата не пройшла» (dunning grace, access preserved) | fix-payment unbuilt; cancel is refused here too (`ScheduleCancellation` guards Active/Trialing only — PastDue's last period already lapsed, nothing clean to defer to) |
| **PastDue or Suspended with a running grace** (#7583, DEC-320, board `TariffGrace`) | the plan line «Pro» · «відстрочка до <day>», under it «Оплата не пройшла. Доступ Pro збережено, поки триває відстрочка.» instead of the status line and the banner (`Subscription.RunningGraceUntil`; never for an operator's own suspension) | none — no key, no cancel row, no «З Pro» list. Once the day passes the row of the state itself applies |
| **Suspended** | «Призупинено» — read-only/core; data preserved, never deleted | **→ plans (#5364)** — the same dock key «Активувати Pro» the no-row state carries |
| **Cancelled** (terminal — the finalize sweep has already run) | «Тепер ви на безкоштовному плані» — access is OFF now, not "until" a date | **→ plans (#5364)** — the dock key «Активувати Pro» — the re-purchase this row called unbuilt now exists (`Subscription.BeginResubscription`, re-arming the same row) |

**The condition of the way back in (since #7445 the dock key «Активувати Pro», before it an assist row) is "does not hold Pro", not "has no row" (#5364).** It read `State == Free`,
which is the no-row case only — so a Suspended or Cancelled subject saw a status line and **nothing to act
on**. That was one of three surfaces making the same substitution at once: the plans page told them they
were already subscribed, and `StartSubscriptionPurchaseHandler` refused a direct call with
`already_exists`. Between them a lapsed studio had no path back to Pro anywhere in the product, and both
real studio tenants on staging were in exactly that state. `PastDue` is deliberately excluded: Pro is still
live there and the thing to fix is the card, which its own banner already says.

The state is conveyed by **status line — dot + text** (§4), never a filled pill and **never colour alone** (an icon/glyph + text always accompanies the tone).

## Payment method — safe-refs only, brand + last-two, NO expiry

Raw card data is never stored or rendered (`billing-subscription-ux.md:25`). The card-on-file is shown from `BillingPaymentMethod.Display` (`CardDisplay`) as **brand + masked tail**, e.g. «Visa •• 50».

**Reality gate (premise-checked against the code, #3221; re-checked after #5041 moved the field names into the acquirer's adapter):** the LiqPay callback that is the *only* construction site of `CardDisplay` (`ReconcileBillingWebhookHandler.CardDisplayFrom`, fed by `LiqPayBillingCallbackTranslator`, which is where the two-digit rule now lives) discloses `sender_card_mask2 = "473118*50"` — **only the last TWO digits**, and **no expiry at all** (the code comment is explicit: *"Expiry is never in a callback and is never guessed"*). So:

- The tail shown is **two** digits, masked (`•• 50`), never a fabricated four.
- **Expiry is not rendered** — there is no source for it in the platform-billing context. The blueprint's "brand, last4, expiry" is an aspiration the current LiqPay integration does not meet; rendering an expiry would mean an always-empty field. Adding expiry (a `CardDisplay` change + a change to what LiqPay capture we parse) is a **separate backend task**, flagged to the owner, not part of this UI slice.
- No card on file (a no-card trial) → the payment-method row reads «Спосіб оплати не додано», not an empty box.

## Invoices — honest empty (backing data belongs to #334)

Invoice/receipt history has **no persistence today** — there is no `Invoice` entity or charge-history table; receipts are explicitly a later consumer (`billing-subscription-ux.md:50`, feature #334). This slice therefore renders an honest **«Історія рахунків зʼявиться згодом»** empty-state line under an «Історія рахунків» section, **never** a fabricated list and never a spinner that resolves to nothing. When #334 lands the backing projection, the list replaces this line in place.

## Weekly limits (#7445, D23-R1 / D23-K9, board `Tariff`)

For a subject that does not hold Pro (the same condition as the way back in) the status line is followed by **«Цього тижня пн–нд»**: one line per limit — the name left, **«N з M»** right, a bar under it. A limit that is used up (N ≥ M) draws its bar in `--fire` and its count in `--fire-ink`, bold; the count is always written, so the state is never colour alone. Then **«З Pro»** with one line per limit — the name left, **«без ліміту»** right in bold `--take-ink`. Prices are not on the board and are not drawn.

- **A space** shows both limits (`QuotaKind.RentableHalls`, `OnlineClassesPerWeek`); **a teacher** shows only the online classes — a teacher offers no halls. Each reads its OWN subject's limit: the space the studio's, the teacher the practitioner's (D23-T5).
- **Read through `IPlanQuotaQuery`**, by way of the readers that own the counts: Leasing's `GetRentableHallQuotaHandler` (halls) and Scheduling's `GetOnlineWeekQuotaHandler` (online classes of the current week, `OnlineWeekQuotaDto.Used`). The week is Monday–Sunday in the owner's zone — the one definition the wizard indicator «Ліміт» (D17-Q) and this screen share (D23-K9).
- **A limit the plan does not set (null)** draws no row. **A read failure hides the section** and leaves the status line — the same degrade as «Документи до підпису»; it never turns the subject's own subscription into the error state.
- **The dock** carries one key, **«Активувати Pro»** (green main key with a label, D52-K1), to the plans the subject can open (a space — `/admin/settings/billing/plans`, a teacher — `/practitioner/settings/billing/plans`, #11976). A subject that holds Pro has no key. This replaces the assist row «Розблокувати Pro»: the board draws the key and no row.
- **States not on the board:** the `Pro до …` header and the lapsed states keep the existing status line and copy; a Pro subject has no limit, so no bars are drawn. The board draws only the free state of a space; the teacher and 1440 px reuse its structure.

## Layout (canon §1.3 / §4a)

- **No `.flow-panel` cards.** One flat column; sections separated by a quiet tonal step + a single faded hairline (`--line`) with a small serif eyebrow label (§1.3 — "if you reach for a box, stop"). Sections: **Plan & state** · **Спосіб оплати** · **Особа, що підписує** *(only when the subject holds a subscription — any non-Free state, #6084)* · **Документи до підпису** *(only when the subject has at least one signing request, #5363)* · **Історія рахунків**.
- **State = a status line** (§4): `--take` dot for Active/Trialing-healthy, `--ouchre` for PastDue/expiring, `--sumi` muted for Suspended/Cancelled/free — always dot **and** text, plus a lucide glyph at the correct optical tier; no filled pill, no colour-only signal.
- **Dates are localized and human** — relative for a countdown («ще 9 днів»), absolute date (no ISO, no time-of-day) for a renewal/active-until. Never a raw `DateTimeOffset` or GUID.
- **A forward CTA is an `AssistRow`** (§6a) — icon avatar · title in `--take` · detail line · trailing chevron — not a full-width button (§4 forbids full-width single-action buttons in this surface). In 3184a the only live assist row is the free-plan → plans forward-nav.
- **This body renders no page title, header, or drum** — those belong to the shell (§4a). **No dock** — settings has none (§5a); this is a read surface besides.

## API

One optional parameter selects the subject. With `Tenant` set (the Studio host), the body reads the tenant subscription; with it null (the practitioner instance), it resolves the actor's `PlatformActorId` from the auth state. State is loaded through the scope-isolated client (below).

| Parameter | Type | Purpose |
|---|---|---|
| `AuthenticationStateTask` | `[CascadingParameter] Task<AuthenticationState>?` | Resolves the `PlatformActorId` (practitioner) subject when `Tenant` is null. |
| `Tenant` | `[Parameter] TenantId?` | Set by the Studio host (`/admin/settings`, #3184b) → reads the tenant subject. Null → the practitioner instance. |

No `RenderFragment` slots; the drum is owned by the shell.

## Data access (ADR-0014 — scope isolation, hard)

The body must **not** constructor-inject a repository, an application handler, or a `DbContext`. It reads through a Web-layer client (`ISubscriptionBillingClient`) whose every method resolves its dependencies from a **fresh `IServiceScopeFactory` child scope** — the `StudioSettingsClient` pattern (ADR-0014). This is not optional here: «Підписка» renders inside the same circuit as its sibling settings bodies and the shell's own gate query, and two components sharing the one circuit-scoped `PlatformDbContext` race and crash (`InvalidOperationException: A second operation…`, #2453). The read model returns a single flat DTO (plan/status/dates + card safe-refs), so one scoped read per open, no lifecycle capture.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| loading | Quiet line-skeletons reserving the final row dimensions (zero layout shift; 150ms show-delay so a fast read never flashes) |
| ready — free (no row) | «Безкоштовний план» + Pro forward-nav assist row |
| ready — Trialing / Active / PastDue / Suspended / Cancelled | The lifecycle status line + dates + card safe-refs + invoices-empty line + (Trialing/Active only, #4482) the cancel action or its confirm step |
| mutation pending (cancel confirm) | The confirm dock's keys disable and the confirm key shows a loading label; the request re-reads the view on completion, it never marks state locally |
| mutation failure (cancel) | An inline `FlowErrorState`-style line (`Subscription.CancelError`) under the confirm area; the subscription stays exactly as it was — full access, confirm step available again |
| forbidden | Practitioner-not-independent should never reach the tab (the ring hides it, §75); a direct hit renders the standard centred access-unavailable line block (tone, no `.flow-panel`) |
| error | `FlowErrorState` with retry (the read failed) — distinct from the *free* state, which is a successful read of "no subscription" |

**«No subscription» is a success, not an error, not empty** — the single most important state distinction here. A failed read shows retry; a subject who is simply on the free plan shows the free status line. Conflating them (rendering free-as-error, or error-as-free) is the defect this row of the table exists to prevent.

## States conveyed

`loading` · `free` · `trialing` · `active` · `past-due` · `suspended` · `cancelled` · `forbidden` · `error`.

## Composition

- **Composes:** status line (§4), `AssistRow` (§6a, free→plans forward-nav), line-rows (§1.3, plan/date/card), the loading line-skeleton.
- **Composed by:** the §4a settings shell — the practitioner «Підписка» drum cell (this slice), and later the Host `/admin/settings` «Підписка» cell (slice b).

## Signer identity — «Особа, що підписує» (#6084, built)

Who actually executes a signature, as distinct from who pays (#4507, DEC-144): `Subscription.SignerIdentity` (nullable, settable more than once — a ФОП signs for themselves, a ТОВ needs its director or an authorised representative, and either can change). Not itself evidence of what a past document was signed under — each `DocumentSigningRequest.Request()` call snapshots the identity at that moment into the request's own immutable `Signer`.

**Governing constraint — the two outbox handlers that open a signing request (`PeriodActSigningRequestOnSettlementHandler`, `LicenceContractSigningRequestOnActivationHandler`) fire from a domain event with no live user to ask, so the identity must already be on file before the event drains.** This section is therefore placed to be filled *proactively*, before a Trialing subject activates or a first invoice settles — not reached only after a signing request already needs it (that reactive shape is what the parent «Документи до підпису» section's own "still open" item 1 originally proposed, and DEC-144 decided against: by the time a request row exists to prompt from, the handler that would have opened it has already deferred and logged a warning, per the next paragraph).

**Archetype: Settings** (§4a) — flat line-fields, **always editable**, never a separate read-only row with a promote-to-edit interaction (unlike `OptionPicker`'s Static mode) — because the value is expected to change (a new authorised representative) and re-entering the same value is the common case, not the exception. No dock; a plain secondary key ends the field group (component-canon §4 forbids a full-width single-action bar). No new primitive: `FlowLineField` (full name, tax id) · `OptionPicker<SignerRole>` in its Inline mode (two options, a segmented control — TS-001) for role. **No component-canon § change is needed.**

**Visibility.** The section renders whenever the subject holds a subscription — `view.State != Free` — regardless of whether any signing request exists yet (contrast the Documents-to-sign section below, gated on ≥1 request). A Free subject has nothing to sign for and sees nothing here, mirroring `Subscription.SetSignerIdentity`'s own guard (refused once `Status == Cancelled`, for the same reason `GrantDiscount` refuses there — nothing left to sign for).

**Fields.**

| Field | Control | Required | Notes |
|---|---|---|---|
| Full name | `FlowLineField` | yes | `SigningIdentity.FullName`; Save stays disabled while blank (client-side, ahead of the domain's `signer_name_required`) |
| Role | `OptionPicker<SignerRole>` (Inline — 2 options ≤ `InlineLimit`) | yes | «Власник акаунта» (`AccountHolder`) / «Уповноважений представник» (`AuthorizedRepresentative`); Save stays disabled while unset |
| Tax id (ІПН / ЄДРПОУ) | `FlowLineField` | no | `SigningIdentity.TaxIdentifier` — distinguishes an authorised representative's own ІПН/ЄДРПОУ from the studio's own, when the studio is a ТОВ |

Pre-filled from `SubscriptionBillingView.SignerIdentity` when one is already on file; blank fields otherwise. The Save key is a plain secondary key (`.sub-signer-key` — same geometry as the Documents-to-sign section's own `.sub-doc-key`, ≥44px hit area, a distinct class only because the two sections can render at once and a shared class would make a single-element lookup ambiguous between them), not a dock — this body has none (§4a, line 79 above).

**Re-drive on save.** A successful save calls `SetSignerIdentityCommand` (already re-read, server-authoritative — the view never marks itself saved locally) **and then re-drives any signing request an earlier settlement/activation event had to defer** for the missing identity (DEC-144 point 2's own named gap), reading idempotency the SAME way the two outbox handlers themselves do — never a capped bulk list, which could silently exclude an old request and open a duplicate (code review finding): for each of the subject's `Confirmed` invoices, `FindByInvoiceIdAsync` — if none exists yet, open the PeriodAct; and — if the subscription is currently `Active` — `FindOpenLicenceContractRequestAsync` — if no request is currently OPEN (a prior request that already reached Signed/Expired/Cancelled does not count, matching the live handler's own resubscription rule, DEC-144 point 4) — open the licence contract. Both are rendered and opened exactly as their outbox-handler counterparts would have, using the identity just saved. This is a best-effort backfill (logged, not surfaced as a save failure): the identity write is the thing the subject asked for, and a rendering/storage hiccup on the backfill half must not make that look like it failed. The signing-request list re-reads afterward either way, so a backfilled row appears immediately when it succeeds.

**Required states:** loading (deferred to the parent body's own loading state — no separate skeleton) · ready, editable (pre-filled or blank) · saving (Save key shows a loading label, both fields and the key disable) · save success (an inline `flow-inline-message-success` line, fields keep their saved values) · save error (an inline `flow-inline-message-error` line under the fields; nothing is cleared, the subject can retry).

**Mobile-first (390px).** Single column, same as every other field group in this body; the Save key sits below the fields, ≥44px hit area, no hover-only affordance.

## Documents to sign — «Документи до підпису» (#5363, built)

The qualified-signature counterpart to the subscription (DEC-125, #4507): the one-time licence contract and a recurring Акт per confirmed invoice, each a `DocumentSigningRequest` (`Pending → AwaitingSignature → Signed | VerificationFailed | Expired | Cancelled`). This section is the **only place in the product a signer reaches** `StartSigningSessionCommand` and `SubmitSignedArtifactCommand`.

**Governing rule — the signature FOLLOWS payment, it never gates it** (owner ruling 2026-09-05, `DocumentSigningRequest.cs`). So the section is calm: a `Pending` request, however old, gets **no banner and no `--ouchre`** and never suggests access is at risk. The one warn-toned state is a signature that was *submitted and rejected*.

**Archetype: Settings** (§4a) — no dock, each row self-contained, inline actions. No new primitive: status line (§4) · line-rows (§1.3) · `FlowUpload` (its own spec) for the artefact · a plain secondary key for Start. **No component-canon § change is needed.**

**Visibility.** The section renders **only when the subject has ≥1 signing request** — it is not an empty state. A subject with none (everyone, until the request-opening slice lands) sees the body exactly as before. Same rule as the free plan: absence is not an error.

One line-row per request, newest first. Title: «Ліцензійний договір» / «Акт за <місяць рік>» (never a GUID, never `PeriodAct`).

| Request status | Status line (dot + text) | Action |
|---|---|---|
| `Pending` | `--sumi` neutral «Очікує підпису» · meta «Доступ до Pro не залежить від підпису» | secondary key **«Підписати»** → `StartSigningSessionCommand` (provider `FileKey` — the only enabled provider) |
| `AwaitingSignature` | `--ai` info «Завантажте підписаний файл» · meta: sign the document with your КЕП in your CSK's app, then upload the signed file · after a failed attempt also «Спроба N з 5» | `FlowUpload` trigger **«Завантажити підписаний файл»** (`.p7s` / `.p7m` / signed `.pdf`) → `SubmitSignedArtifactCommand`; two quiet line-links: **«Завантажити документ»** (the fixed PDF to sign) and **«Переглянути»** (the same text readable on the page — the phone path) |
| *(submitting — client-only, not a persisted state)* | `--ai` «Перевіряємо підпис…» | trigger disabled + loading label; the handler verifies **inline**, so this is one awaited call, and the row then **re-reads from the server** — it never flips locally |
| `Signed` | `--take` «Підписано» · meta «<certificate subject> · <date>» | none |
| `VerificationFailed` | `--ouchre` «Підпис не пройшов перевірку» · meta = the **localized** reason · «Спроба N з 5» | secondary key **«Спробувати ще раз»** → the retry command (`VerificationFailed → AwaitingSignature`); the row then becomes the *awaiting* row above. Never rendered once attempts are exhausted |
| `Expired` / `Cancelled` | `--sumi` «Термін підписання минув» / «Скасовано» · a request cancelled by **exhausted attempts** says so («Вичерпано спроби підпису») | none — resolved by hand (open question 3) |

**Required states:** loading (line-skeleton rows, same 150ms show-delay, zero layout shift) · error (`FlowErrorState` + retry, distinct from "no requests") · submit failure (inline `role="alert"` line under the row, the row stays exactly as it was and the upload trigger is available again) · a **wrong file type / oversize** artefact is refused **client-side** before the call (`.p7s`/`.p7m`, bounded size), so a bad pick never reaches the verifier.

**Mobile-first (390px).** The row is a single column: title, status line, meta, then the action **below** — never a trailing button that squeezes the title. Both actions have a ≥44px hit area; **no hover-only affordance**. The upload trigger opens the OS file picker (a touch device hands the `.p7s` off to the user's own KEP app — the expected flow, nothing to build).

**Provider.** Дія.Підпис is not wired (third-party approval pending), so there is **no provider picker**: one action, `FileKey`. When `DiiaSignatureVerifier` lands, `Pending` gains a two-way choice — that is a new design question, not a reason to build the picker now.

**Data access.** Through a **new Web-layer client** (`ISigningClient`, scope-isolated per ADR-0014, the `SubscriptionBillingClient` pattern) — the body never injects a handler, repository or `DbContext`. Two reads/writes: list the subject's requests (flat DTO: id, kind, period label, status, certificate subject, signed-at, localized failure key) and the two commands above. A **subject check is mandatory in the client**: the commands take only a `RequestId`, so without it any authenticated user could sign or probe another subject's request.

### Decisions (owner, 2026-09-21)

1. **Delivery — a fixed PDF, rendered once.** When a request is opened the server renders the document to a PDF (**PDFsharp**, MIT), stores it, and **pins its SHA-256 on the request**. «Завантажити документ» serves those exact bytes **through the app**, behind the subject check — no public URL, no presigned link. «Переглянути» shows the same text on the page. The signer signs it in their CSK's own application; the surface never sees a private key. Accepted uploads: `.p7s`, `.p7m`, or the signed PDF (PAdES — `FileKeyVerifier` already reads it).
2. **The signed content must be the document we issued.** Today `FileKeyVerifier` checks signature validity, chain and signer correlation but receives no expected document, so any valid signature by that person passes. The upload is therefore verified against the pinned hash; a mismatch is a `VerificationFailed` with its own localized reason. This is a domain change and belongs to the request-opening slice, not to this body.
3. **Retry — R1, capped at 5.** `VerificationFailed → AwaitingSignature` on the *same* request, keeping `Provider`; the aggregate records an attempt count and the last failure reason, and every `SignatureVerificationFailed` event stays in the outbox as history. After the **5th** failed attempt the request moves to `Cancelled` with reason «exhausted attempts» and the retry key disappears. No new status value is added, so no ordinal-enum renumbering risk.

### Still open — flagged, not decided

1. ~~**Who supplies `SigningIdentity`**~~ — **RESOLVED (#6084, DEC-144).** The «Особа, що підписує» section above, *not* a form inline in this one — captured proactively (before a request needs it), not at request-opening time, since the two outbox handlers that would prompt for it have no live user to ask.
2. **Failure reasons are keys/strings, not copy** — they need a mapping to localized text (including the new hash-mismatch reason) before the UI shows them; a raw key must never render.
3. **What happens after attempts are exhausted?** The row says «Вичерпано спроби підпису» and offers nothing. A support path (and who reopens the request) is an owner call; the copy on that row waits for it.
4. **Where the contract text comes from.** The licence contract lives in `ContentHub.LegalDocument` (versioned, published); Platform may not reference ContentHub, so the text reaches the renderer through an explicit contract. The Акт is built from invoice data Platform already owns.

## Discrepancies / backlog — flag for owner review

1. **Expiry is not shown (premise-checked, #3221).** The blueprint says brand/last4/expiry; the LiqPay integration provides brand + last-**two** + no expiry. This slice shows brand + `•• NN`. Extending to a real expiry (and a real last4) is a **backend** task on the LiqPay capture/parse, not this UI — flagged to the owner. If the owner wants expiry, it blocks on that backend change, not on this slice.
2. **Convert/fix/restore/reactivate remain unbuilt (#4482 shipped cancel only).** Confirm the incremental-action split is acceptable (recommended — cancel was the action #3184b's own body explicitly deferred and named; the rest need their own domain guards + confirm-flow design, not a bigger single slice).
3. ~~**Studio «Підписка» (Host-only) needs a new Host-only policy**~~ — **RESOLVED (#3231/3184b), premise-checked moot.** `StudioStaff = RequireRole(Host)` and all `/admin/*` inherits it (`Admin/_Imports.razor`), so the Studio instance is already Host-gated; no new policy. Active-facet gating (vs raw role) is an admin-wide concern, not billing-specific — a separate task if wanted.
4. ~~**Practitioner free-plan → plans destination.**~~ — **RESOLVED (#11976):** `/practitioner/settings/billing/plans`, the same body for the practitioner subject. The #3183 plans page is `/admin/settings/billing/plans` under the `StudioStaff` policy; an independent practitioner is not StudioStaff. The practitioner free→Pro forward-nav needs a practitioner-reachable comparison destination. For 3184a the free state is shown honestly; the exact practitioner upgrade route is confirmed before wiring the assist row's target (may reuse a `[Authorize]` comparison instance).
5. **Bug found and fixed by #4482: the `Cancelled` state's copy was wired to the wrong fact.** 3184a/3184b's `Subscription.Cancelled.Meta` said *"Active until {0}, then moves to the free plan"* for `SubscriptionStatus.Cancelled` — but that status is the row AFTER the terminal `Cancel()` has already run (access is off, `NextChargeAt` cleared). Nothing had ever exercised the real terminal state because no write path existed yet to reach it outside a raw webhook/admin call. #4482 moves that copy to the new `CancelRequested`-scheduled state (where it is actually true) and gives `Cancelled` its own honest post-lapse line. `Cancelled_Renders_ActiveUntil` (the test that encoded the bug) is renamed/rewritten in `SubscriptionSettingsBodyTests.cs`.
6. **The confirm-step UI is new, not in `mockup.html` yet.** Component-canon §4's "no full-width single-action buttons" rule is honoured (an inline link, then a compact two-key dock scaled from the §4a dock geometry — never a full-width bar), but the mockup itself was not updated to draw it pixel-for-pixel. Flagged for the owner to review against the live surface before treating the confirm step's exact visual shape as ratified.

## Row captions (#7162)

The tariffs link row (`Billing.Tariffs.LinkDetail`) carries no `Detail`: it is an action row, titled by the act (component-canon §4b).
