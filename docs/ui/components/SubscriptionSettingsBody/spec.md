# SubscriptionSettingsBody — spec

| field | value |
|---|---|
| **Type** | `SubscriptionSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/SubscriptionSettingsBody.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §1.3 (lines, not cards) · §4 (status line — dot + text, never a filled pill) · §4a (editing surface — settings, no dock) · §6a (assist row for a forward-nav action) |
| **Page canon** | [`../../page-canon.md`](../../page-canon.md) §75 (the ring's «Підписка» tab — practitioner *(independent)* / host) · §76 («Підписка» = platform billing, separate tab from the acquiring «Платіжна система») |
| **Vocabulary** | Settings *(drum-cell body — the «Підписка» category detail)* |
| **Эталон** | TRC-BILLING-001 → [`../../blueprints/billing-subscription-ux.md`](../../blueprints/billing-subscription-ux.md) |
| **Primitives** | status line (§4) · `AssistRow` (§6a) · line-rows (§1.3) |
| **Related** | [`../../pages/admin/settings/billing/plans/spec.md`](../../pages/admin/settings/billing/plans/spec.md) (`/admin/settings/billing/plans` — the upgrade destination, #3183) · sibling Studio surface `/admin/settings/billing` (#3184, later slice) |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Issue** | #3221 (3184a — read model + practitioner read-only «Підписка») · parent Feature #3184 · epic #3175 |
| **Status** | **shipped — practitioner (#3221, merged) + Studio (#3231/3184b)** — read-only, both subjects. Mockup owner-approved (Danylo, 2026-07-22). The «subscription» category rendered `SettingsStubBody` until this. Action CTAs (cancel/renew/convert) are slice #3184c. |

## Purpose

The **subscriber-facing subscription surface** — the detail rendered inside the §4a settings surface when the **«Підписка»** category is active. It is where a subject sees, and (later slices) manages, *their own* FlowOS Pro subscription: current plan, lifecycle state, next-renewal / trial-ends / active-until dates, the card-on-file safe-refs, and invoice history.

This body serves **both subjects** (never both at once). The **practitioner** instance (`/practitioner/settings` → «Підписка», independent practitioners only, page-canon §75; #3221) resolves the actor from the auth state. The **Studio** instance (`/admin/settings` → «Підписка»; #3231/3184b) is the same body passed the tenant subject via its `Tenant` parameter, **Host-gated by the admin area's existing `StudioStaff = RequireRole(Host)` policy** — no new policy (the earlier "needs a Host-only gate that does not exist" was wrong: `/admin/*` already requires the Host role). One body, two subjects (`SubscriptionSubject.Practitioner` / `.Studio`).

**Scope of slice 3184a — READ-ONLY.** This slice renders *state*, it does not mutate it. Convert-trial, fix-payment, restore, reactivate and cancel are **CTAs deferred to slice b** — where a destination already exists (the #3183 plans page) the surface shows a forward-nav assist row; where it does not, the state is shown without a live action. The blueprint's *"the UI reflects state, it does not infer it"* (`billing-subscription-ux.md:39`) is the governing rule: every field here comes from server state, nothing is computed client-side from a payment result.

## The two payment contexts — do not confuse

Page-canon §76 is the hard boundary: **«Підписка»** is the studio's/practitioner's **FlowOS platform subscription** (studio→platform billing, this body). **«Платіжна система»** is the *separate* acquiring tab (receiving client→studio payments — Monobank/LiqPay connect, payouts). They are two tabs, never commingled (AGENTS.md · `saas-readiness.md`). This body reads the **Platform** billing context only (`Subscription` + `BillingPaymentMethod` aggregates), never the Payments module's `StoredPaymentMethod`.

## The free product is the absence of a subscription

A subject with **no** `Subscription` row is not an error and not an empty billing account — it **is** the whole free/core product (`Subscription.cs:11`, entitlement gate #3179). The body's default state for such a subject is therefore an honest *"you are on the free plan"* line + a forward-nav to the Pro comparison (#3183), **not** a "no data" / error panel.

## Lifecycle states (billing-subscription-ux §Subscription Lifecycle)

Server-authoritative (`Subscription.Status` + the dates). Each state's read-only treatment in this slice, and the CTA that arrives in slice b:

| State | Shown (read-only, 3184a) | CTA (slice b) |
|---|---|---|
| **(no row)** — free/core | «Безкоштовний план» status line + what Pro adds | → plans (§6a assist row, forward-nav — destination exists) |
| **Trialing** | «Пробний період» + countdown to `TrialEndsAt` (relative, localized) | convert / add-card |
| **Active** | «Pro активна» + «наступне поновлення <date>» from `CurrentPeriodEndsAt` | — |
| **PastDue** | prominent `--ouchre` status banner «Оплата не пройшла» (dunning grace, access preserved) | fix-payment |
| **Suspended** | «Призупинено» — read-only/core; data preserved, never deleted | restore |
| **Cancelled** | «Активна до <date>» from `CancelledAt`/`CurrentPeriodEndsAt`, then lapses to core | reactivate |

The state is conveyed by **status line — dot + text** (§4), never a filled pill and **never colour alone** (an icon/glyph + text always accompanies the tone).

## Payment method — safe-refs only, brand + last-two, NO expiry

Raw card data is never stored or rendered (`billing-subscription-ux.md:25`). The card-on-file is shown from `BillingPaymentMethod.Display` (`CardDisplay`) as **brand + masked tail**, e.g. «Visa •• 50».

**Reality gate (premise-checked against the code, #3221):** the LiqPay callback that is the *only* construction site of `CardDisplay` (`ReconcileBillingWebhookCommand.cs:227`) discloses `sender_card_mask2 = "473118*50"` — **only the last TWO digits**, and **no expiry at all** (the code comment is explicit: *"Expiry is never in this callback and is never guessed"*, `:221`). So:

- The tail shown is **two** digits, masked (`•• 50`), never a fabricated four.
- **Expiry is not rendered** — there is no source for it in the platform-billing context. The blueprint's "brand, last4, expiry" is an aspiration the current LiqPay integration does not meet; rendering an expiry would mean an always-empty field. Adding expiry (a `CardDisplay` change + a change to what LiqPay capture we parse) is a **separate backend task**, flagged to the owner, not part of this UI slice.
- No card on file (a no-card trial) → the payment-method row reads «Спосіб оплати не додано», not an empty box.

## Invoices — honest empty (backing data belongs to #334)

Invoice/receipt history has **no persistence today** — there is no `Invoice` entity or charge-history table; receipts are explicitly a later consumer (`billing-subscription-ux.md:50`, feature #334). This slice therefore renders an honest **«Історія рахунків зʼявиться згодом»** empty-state line under an «Історія рахунків» section, **never** a fabricated list and never a spinner that resolves to nothing. When #334 lands the backing projection, the list replaces this line in place.

## Layout (canon §1.3 / §4a)

- **No `.flow-panel` cards.** One flat column; sections separated by a quiet tonal step + a single faded hairline (`--line`) with a small serif eyebrow label (§1.3 — "if you reach for a box, stop"). Sections: **Plan & state** · **Спосіб оплати** · **Історія рахунків**.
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
| ready — Trialing / Active / PastDue / Suspended / Cancelled | The lifecycle status line + dates + card safe-refs + invoices-empty line |
| forbidden | Practitioner-not-independent should never reach the tab (the ring hides it, §75); a direct hit renders the standard centred access-unavailable line block (tone, no `.flow-panel`) |
| error | `FlowErrorState` with retry (the read failed) — distinct from the *free* state, which is a successful read of "no subscription" |

**«No subscription» is a success, not an error, not empty** — the single most important state distinction here. A failed read shows retry; a subject who is simply on the free plan shows the free status line. Conflating them (rendering free-as-error, or error-as-free) is the defect this row of the table exists to prevent.

## States conveyed

`loading` · `free` · `trialing` · `active` · `past-due` · `suspended` · `cancelled` · `forbidden` · `error`.

## Composition

- **Composes:** status line (§4), `AssistRow` (§6a, free→plans forward-nav), line-rows (§1.3, plan/date/card), the loading line-skeleton.
- **Composed by:** the §4a settings shell — the practitioner «Підписка» drum cell (this slice), and later the Host `/admin/settings` «Підписка» cell (slice b).

## Discrepancies / backlog — flag for owner review

1. **Expiry is not shown (premise-checked, #3221).** The blueprint says brand/last4/expiry; the LiqPay integration provides brand + last-**two** + no expiry. This slice shows brand + `•• NN`. Extending to a real expiry (and a real last4) is a **backend** task on the LiqPay capture/parse, not this UI — flagged to the owner. If the owner wants expiry, it blocks on that backend change, not on this slice.
2. **Action CTAs (convert/fix/restore/reactivate/cancel) are slice b.** 3184a is read-only. Confirm the read-only-first split is acceptable (recommended — a state-reflecting surface is shippable and safe; the mutations need the domain commands wired + confirm flows).
3. ~~**Studio «Підписка» (Host-only) needs a new Host-only policy**~~ — **RESOLVED (#3231/3184b), premise-checked moot.** `StudioStaff = RequireRole(Host)` and all `/admin/*` inherits it (`Admin/_Imports.razor`), so the Studio instance is already Host-gated; no new policy. Active-facet gating (vs raw role) is an admin-wide concern, not billing-specific — a separate task if wanted.
4. **Practitioner free-plan → plans destination.** The #3183 plans page is `/admin/settings/billing/plans` under the `StudioStaff` policy; an independent practitioner is not StudioStaff. The practitioner free→Pro forward-nav needs a practitioner-reachable comparison destination. For 3184a the free state is shown honestly; the exact practitioner upgrade route is confirmed before wiring the assist row's target (may reuse a `[Authorize]` comparison instance).
