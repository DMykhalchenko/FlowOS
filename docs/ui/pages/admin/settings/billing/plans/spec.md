# Plan comparison / upgrade (`/admin/settings/billing/plans`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/settings/billing/plans` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/Billing/PlanComparisonPage.razor` (host) → `Components/Shared/Settings/PlanComparisonBody.razor` (the body, #11976) |
| **Layout** | Admin (auth inherited from `Admin/_Imports.razor` — `[Authorize(Policy = StudioStaff)]`) |
| **Auth** | auth (StudioStaff/Host) — the billing surface is StudioOwner-only in the full build (`billing-subscription-ux.md` §Billing Account); the scaffold inherits the admin StudioStaff policy |
| **Archetype** | Admin (tablet/laptop-first, must not break mobile) |
| **Mockup** | `./mockup.html` *(to author — the full capabilities × plans grid; the scaffold below ships first)* |
| **Эталон** | TRC-BILLING-001 → `docs/ui/blueprints/packaging-pricing-entitlement-ux.md` (capabilities × plans) · `docs/ui/blueprints/billing-subscription-ux.md` |
| **Status** | **partially real (#4477, re-priced #4531/DEC-093, subject-kind-priced #4537, offer-acceptance #4890)** — the ONE paid tier (Pro), priced by period AND subject kind. This page always purchases FOR A TENANT (`GetForTenantAsync`/`StartPurchaseForTenantAsync`), i.e. a Studio subject, so it displays and charges the Studio rate: 1500 / 8100 / 15000 UAH — month / six-month / year (a solo Practitioner subject, reached from a different surface, pays 500 / 2700 / 5000 instead). Purchases for real via the STAND'S CONFIGURED acquirer's hosted capture (#5162 — `PlatformBilling:Provider`, ADR-0020; LiqPay until the owner's 2026-09-05 ruling, Monobank after it) and renews at that same period; the full capabilities × plans grid and the billing account (manage/cancel/invoices) are still pending (#4402/pricing catalogue, #3184) |

## The first screen — board Tariff (#10589, D23-R1)

The page opens with the board `Tariff`, not with the purchase: the title «Тариф»; the state («Без Pro · безкоштовно», or «Pro · до <дата>»); for a space without Pro «Цього тижня · пн–нд» with two limit lines as bars — «Зали в оренду N з M» and «Онлайн-заняття N з M», the exhausted one in the key rose; «З Pro» with «без ліміту» for both; the dock key «Активувати Pro» leading to the purchase cards below. The numbers come from the guards' own reads (Leasing `GetRentableHallQuota`, Scheduling `GetOnlineWeekQuota`), never from literals; a failed read hides the bars instead of showing zero. A Pro space sees the state and «З Pro» only. The space name above the title of the board is not drawn yet.

## Pro limits — behind `Release.Platform.ProLimits` (D52-X66a, X66b, #12216 layer 2d)

With the flag on, and for a subject without Pro:

- **«Цього місяця · <місяць>»** comes first: «Онлайн-оплати N з 20», the counter amber from 80 % and in the key rose at the limit, and the line «Після 20 — до 1 січня лише оплата на місці». The reading is the one «Оплата» shows (`GetOnlinePaymentQuotaAsync`); it is null for a payee with no limit, so the section is then absent.
- **«Зараз»** (D52-X66d, behind `Release.Platform.ProLimits`; a space, never a teacher) holds the count limits as bars: «Зали в оренду», «Товари в магазині N з 3» and «Сайти з віджетом N з 1» — the board's block, which also takes the halls row out of «Цього тижня». «Цього тижня» keeps «Онлайн-заняття» alone. The shop's and the widget's numbers come from `ShopProductQuota` and `WidgetSiteQuota`; a studio with no limit (Pro) or with the limits off has no row.
- **«З Pro»** with the limits on is ONE row, as the board draws it: «Онлайн-оплати, онлайн-заняття, зали, товари, сайти» (a teacher: the first two), «без ліміту». With the limits off the older per-limit rows stay.
- The note «Без Pro доступне все — до ліміту…» sits under the rows.
- **«Спробувати Pro»** is the only place a trial starts (X66b item 1): a dock key before «Активувати Pro», offered only to a subject that has never had a subscription (the Free, no-row state), never to a lapsed one. It calls `ISubscriptionBillingClient.StartTrialFor*Async` → `IProTrialGrantService.EnsureTrialAsync` (a studio's is the owner's); on success the page reads the subscription again and shows Pro; a refusal is the localized reason under the rows (`platform.subscription.trial_unavailable`).

With the flag off none of this draws, and the dock keeps its one key.

## The teacher's instance — `/practitioner/settings/billing/plans` (#11976)

The same body serves a teacher's OWN subscription (`SubscriptionSubject.Practitioner`, no tenant) from `Practitioner/PractitionerPlansPage.razor` (policy `Practitioner`; the space's page stays owner-only, DEC-257). Boards: the same `Tariff`, `TariffTrialBuy`, `TariffExtendBuy` (board-index row `/practitioner/settings` names `Tariff`). What differs, and only this: the prices are the practitioner rate (500 / 2 700 / 5 000 UAH, `SubscriptionPlanPricing`), read from the same table the purchase charges; the week shows «Онлайн-заняття» alone and «З Pro» has no halls row, because a teacher offers no halls (the same split as `SubscriptionSettingsBody`, D23-R1); the back link goes to the teaching settings; the acquirer returns her to this route. Every teacher-side «Активувати Pro» — her «Підписка», «Налаштування платежів», booking settings, the class wizard's Pro refusals — leads here, not to the public `/pricing`, which sells nothing. A session with no person on it is refused (access unavailable), never shown a free plan.

## Purpose

The **in-app upgrade destination**: the capabilities × plans comparison a non-Pro studio reaches when it wants to unlock a Pro feature. This is the single surface every "Upgrade to unlock" path lands on — the in-ring **«Розблокувати Pro»** assist row (below), a locked-feature affordance, and Studio Settings → Billing.

It is the read-only *"here is what Pro gives you, and how to get it"* surface. It is **not** the billing account (payment method, invoices, cancellation) — that is `/admin/settings/billing` (#3184) and depends on the billing lifecycle (#3180). This page depends only on the shipped entitlement query (`IProEntitlementQuery`, #3179): it needs to know the subject's current plan to mark it, nothing lifecycle-driven.

Blueprint: *"The product describes plans on a comparison surface (capabilities × plans) used both publicly (marketing) and in-app (upgrade)"* (`packaging-pricing-entitlement-ux.md` §Pricing). This spec covers the **in-app** instance; a public marketing instance may reuse the same component under a `[AllowAnonymous]` landing route later.

## The show-but-gate contract (owner ruling, Danylo 2026-07-21)

The non-Pro experience is **show-but-gate, never hidden, never a dead 403** (`packaging-pricing-entitlement-ux.md` §Locked/Unavailable Feature UI States). For FlowOS's ring-of-cells IA specifically, the owner ruled **"in-ring Unlock-Pro affordance"**:

- **Per-feature Pro cells stay ABSENT from the ring** for a non-Pro studio (Shop's «Товари»/«Замовлення» #3181; «Досягнення» is no longer Pro, #6960, and is hidden from the ring for every studio until #6274) — the ring is *"commitments you have"*, and a cell you cannot act on is not a commitment. This is already shipped and is **not** reworked.
- Instead, one persistent **«🔒 Розблокувати Pro»** **assist row** appears in the ring for a non-Pro studio, → this page. It is a canonical **assist row** (`component-canon.md` §6a — a suggested action marked by its title's `--take` colour, sitting inline in the stream), **not** a new component and **not** a dead per-feature cell. It names what Pro unlocks (Магазин · Онлайн-заняття …) and carries the forward-nav to this comparison.

This satisfies the blueprint's *"the path to unlock is discoverable"* while keeping the ring honest (zero dead cells). The precedent for "shown, not hidden — lock glyph in the drum" is the first-run disciplines hard-gate (`page-canon.md` §First-run); this is the entitlement analogue on a different axis.

## Component inventory

Composes (closed vocabulary — `component-canon.md`): **Header** (title + back to Settings) · **Plate**-tier plan cards or a capabilities × plans table (Admin archetype allows a wider comparison layout; on mobile it collapses to stacked per-plan cards). The **current plan** is marked (badge, not colour alone — `packaging:35` icon+text). Each higher plan card carries **one** primary action — «Порівняти» is passive; the CTA is the upgrade trigger.

No bespoke pattern: the comparison is a table/card grid, the CTA follows the button law, and the surface lives inside the Admin settings shell.

## Pro capability list (#5366)

The feature list above the plan cards names what Pro unlocks, and it must name the SAME set the
public `/pricing` capability table names (`docs/ui/pages/pricing/spec.md` §What Pro actually
unlocks) — both surfaces are read against the same `IProEntitlementQuery` gates, and a subscriber
gets the same subscription whichever surface sold it:

| Capability | Order | Why |
|---|---|---|
| **Online payments** — connect LiqPay or Monobank | 1st | The gate a visitor of THIS page actually hit — `PaymentProviderConnectionsClient.IsProAsync` (#4337) is what routes the in-ring «Розблокувати Pro» assist row here. Naming it first matches why the visitor arrived. |
| **Online classes** — a class with a room link instead of an address, link visible only to booked clients | 2nd | `CreateScheduleSlotHandler` / `CreateSlotSeriesHandler` Pro gate (#6978/DEC-163). Same inclusions and exclusions as `/pricing` spec §What Pro actually unlocks. Achievements left the list (#6960). |

**Shop is absent, deliberately, matching `/pricing` (#4894).** `ShopAdminClient` (#3181) gates
correctly, but Shop has no public-facing surface (#4765) and a card checkout is refused without a
wired fiscalization path (`docs/domain/shop.md:89`). A capability the page cannot substantiate must
not sit beside a subscription it justifies. Restore it here at the same moment it returns to
`/pricing`, never on one surface alone — a second silent divergence between the two surfaces is
exactly the failure this section exists to prevent.

Wording reuses `/pricing`'s ratified copy (`Pricing.Pro.Cap3`/`Pricing.Pro.Cap2` — Cap2 is Online classes since #6960), split into a
name + one-line detail to fit this page's feature-list markup — not re-authored, so the two
surfaces read as the same claim rather than a paraphrase of it.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| loading | Skeleton matching the plan-card grid (zero layout shift) |
| ready (non-Pro) | Plans shown; current (free/core) plan marked; higher plans carry «Upgrade to unlock» CTA |
| ready (lapsed subscription) | **A row that grants nothing is not a subscription for this page's purposes (#5364)** — `Suspended`, `Cancelled`, and a `Trialing` row past its `TrialEndsAt` all show the purchase cards, exactly like `Free`. The purchase re-arms the row the subject already has (`Subscription.BeginResubscription`) rather than creating a second one, at the newly chosen period, and the capture callback activates it through the same door as a first purchase |
| ready (already subscribed) | **Pro is live right now** — `Active`, `PastDue`, or `Trialing` inside its window (i.e. `Subscription.GrantsPro`) → an icon+text "already subscribed, check Settings → Subscription" notice instead of the purchase cards; there is genuinely nothing to buy, and the handler refuses a second purchase on the same grounds (`platform.subscription.already_exists`). **This row said "any non-Free state" and named Suspended/Cancelled among them until #5364, and that was the whole defect**: `Free` is the NO-ROW case, so "non-Free" asks whether a row exists, not whether Pro is live, and the two disagree on exactly the subjects who need this page most. Both real studio tenants on staging sat in it, told they were already subscribed by a page whose every sibling gate treated them as free. The `already_exists` clause was not a justification either — it was the same defect on the server side, and it is now conditioned on the same entitlement |
| permission-denied | Non-StudioOwner reaching the route → the standard admin access panel (billing is StudioOwner-only) |
| error | Read failure is logged and the page falls back to `_forbidden`-style access-unavailable messaging; no plan catalogue exists yet to fail loading separately |
| **upgrade action (Pro, by period)** | **Real (#4477, re-priced #4531/DEC-093)** — «Оформити підписку» on the month/six-month/year card starts the purchase (`StartSubscriptionPurchaseHandler`), creates the Subscription row **at that period**, and hands the payer off to the configured acquirer's hosted capture in a new tab. **The handoff has two shapes and the page must support both** (#5162): a signed form the browser POSTs (LiqPay), or a redirect to a URL the acquirer's API returns (Monobank). The page must not name an acquirer's address itself — it did, hard-coded, until #5162. The subscription activates only once `ReconcileBillingWebhookHandler`'s callback lands — this page never marks it upgraded itself — and every renewal reuses the SAME period and price (`SubscriptionPlanPricing.PriceFor(subscription.Period)`), never a flat monthly fallback. Each purchase card discloses, before the CTA, that the card is saved and the subscription renews automatically until cancelled (#4506) — and that disclosure is unconditional, which places a REQUIREMENT ON EVERY ACQUIRER on this path, not merely a description of one. LiqPay honours it with `recurringbytoken = 1`; Monobank only if the invoice is created with `saveCard` and a `walletId` (#5162). An acquirer that cannot save the card MUST NOT be offered here, because the page would go on promising automatic renewal that will not happen — a statement about the buyer's money, made before they click. This is why the sentence was rewritten in #5162 rather than merely re-pointed: as written it justified the disclosure by one provider's flag, so the next provider would have satisfied the spec's letter and broken its promise. |

## Behaviour

- **Primary action:** the «Оформити підписку» CTA on each period card (month/six-month/year) starts the real purchase (`ISubscriptionBillingClient.StartPurchaseForTenantAsync`) and hands off to the configured acquirer's hosted capture, in whichever of the two shapes above that acquirer uses. The full capabilities × plans grid stays a comparison-only affordance, not this page's problem yet.
- **Recurring-charge disclosure (#4506):** each purchase card shows, directly above its CTA, that the card is saved and the subscription renews automatically until cancelled — reusing the app's already-approved vocabulary for this (`SharedResource` `Subscription.Active.MetaNoDate` "Поновлюється автоматично" and `PublicResource` `Pricing.Disclosure.RefundValue` "Скасування підписки припиняє наступні списання"), not new legal copy. This is deliberately an interim, mechanism-only fix: the disclosure's exact final wording is the owner/legal's call together with the offer rewrite (#1411, sibling of #4505) — do not treat this line as settled legal text.
- **Offer-acceptance line (#4890):** ONE line under the three period cards — *«Оформлюючи підписку, ви приймаєте: Публічна оферта (ред. N) · Політика повернення (ред. N)»* — each naming its edition and linking to `/offer` and `/refund-policy` in a new tab. Under the grid rather than repeated per card, because all three CTAs conclude the same contract and three copies of legal text buries it at 390px; the per-card recurring disclosure stays where it is (it is about the CHARGE, this is about the CONTRACT).
  - The editions shown come from `ISubscriptionBillingClient.GetTermsInForceAsync`, and the page **carries that same list into the purchase**, where the handler refuses if it no longer matches what is in force (`platform.subscription.terms_changed`; the page then re-reads so the next click accepts the new edition). Reading "the same resolver" is **not** on its own enough: a Blazor Server circuit lives for hours, and a deploy publishing a new offer inside one is an ordinary event, not a race. Comparing at purchase time is what makes "what the buyer was shown and what the row stores cannot disagree" true rather than merely likely.
  - **Terms unknown → the purchase is WITHDRAWN, not merely undisclosed.** Nothing published, a kind this page cannot name, or a failed read all render one error notice *in place of* the period cards — prices included. Hiding only the line would leave a working Buy button beside no statement of what is being agreed to, and its click would record an acceptance the buyer never saw; a price beside no purchasable action is an advert, which is `/pricing`'s job. The server refuses the same case (`platform.subscription.terms_not_published`), so the CTA would be a dead end regardless.
- **Entitlement-aware:** reads the subject's current subscription via `ISubscriptionBillingClient.GetForTenantAsync` (backed by `IProEntitlementQuery`/`ISubscriptionRepository`) to decide **holds Pro** (already-subscribed notice, no cards) vs **does not** (purchase cards) — the latter covering both the never-subscribed subject and the lapsed one. The answer is carried on the view as `SubscriptionBillingView.GrantsPro`, which is `Subscription.GrantsPro` — **the same answer every feature gate reads** — and is deliberately NOT re-derived from `State` on the surface: re-deriving it as `State != Free` is what produced #5364 on this page, in `SubscriptionSettingsBody`, and nowhere else only because `PaymentsSettingsBody` happened to ask `IsProAsync` directly. A failed read leaves it FALSE, i.e. the cards stay reachable: the handler refuses a genuine double-purchase by itself, whereas a false "already subscribed" is a dead end the buyer cannot escape. Server-authoritative throughout — the UI never infers plan or activation from a local result (`billing-subscription-ux.md:39`); the state shown only ever changes once the subject is re-read.
- **Data dependency:** month / six-month / year prices (1500 / 8100 / 15000 UAH, the Studio rate — this page always purchases for a tenant) are read from `SubscriptionPlanPricing.PriceFor(SubscriptionSubjectKind.Studio, BillingPeriod)` (Platform.Domain, #4537) — the SAME source `StartSubscriptionPurchaseHandler` charges for a Studio subject, so the displayed price and the actual charge cannot disagree, whichever acquirer is configured. This is a DIFFERENT source from `/pricing` (`PricingCatalogueOptions`, config-bound, #4402) — that page shows the Practitioner rate only as marketing copy, with no code path to this table (the Studio rate isn't publicly offered there yet — #4572) — so the two must still be kept in sync BY HAND when the ratified numbers change; do not read them as structurally unable to drift. The full capabilities × plans grid (feature-by-feature) still needs a plan catalogue and is unbuilt (#4402/pricing).
- **Responsive:** wide = capabilities × plans table (columns = plans); narrow = stacked per-plan cards, current plan first. Mobile-first; the Admin archetype must not break at 390px. The three period cards ship as a simple three-up/stacked grid (`.pc-plans`), not the full table — that table is still the #4402 backlog item.
- **Single-tariff language (DEC-093, #5366).** There is ONE paid tier priced by period, not a ladder of plans — the page title, aria-labels and the "full comparison coming soon" notice must speak in those terms (a period/subscription, not "plans"). The "full comparison coming soon" notice is scoped inside the SAME branch as the purchase cards (ready + Free + terms known) — it must not render to someone who is offered nothing to buy at all (forbidden, already-subscribed, terms-unknown), because a "comparison coming soon" beside no purchasable action reads as a promise made to the wrong audience.

## Scope boundaries (what this page is NOT)

- **Not the billing account** (`/admin/settings/billing`, #3184): payment method, invoice history, cancellation.
- **Not the lifecycle states**: Trial countdown, Past-due grace, Suspended read-only, Cancelled "active until <date>", Limit-reached meters — all need live subscription server-state (#3180, unbuilt). They render on the billing account / the gated features themselves, not on this comparison surface. Tracked as separate #3183 slices behind #3180.
- **Not the security boundary**: entitlement is enforced server-side (the Shop endpoint filters, #3181). This surface is discovery + affordance only.

## Discrepancies / backlog

- **#3183** — page + mockup to build (this spec is the spec-first artifact). The in-ring «Розблокувати Pro» assist row is additive to `FeedGroupPolicy`/`DefaultActiveFeedStore`; sequence it **after** #3182 merges to avoid a shared-file collision.
- **#4477 (done)** — purchase via a LiqPay hosted-capture checkout, reusing #3180's billing lifecycle.
- **#4531 / DEC-093 (done)** — corrected the #4477 reading: 500/2500/5000 (now 500/2700/5000) are the ONE paid tier's three PERIODS, not three plans. `SubscriptionPlan.Starter`/`Business` are withdrawn from sale (not deleted — persisted by ordinal, append-only); the period purchased is now also the recurring cadence, so a six-month buy renews six-monthly, never monthly.
- **#4537 (done)** — pricing now also varies by subject kind. This page purchases for a tenant (Studio), so it moved from the flat 500/2700/5000 to the Studio rate 1500/8100/15000; a solo Practitioner subject (a different surface, not this page) stays at 500/2700/5000.
- **#4890 (done)** — the purchase now records WHICH editions of the offer and refund policy the buyer accepted, and when, on the `Subscription` row (`AcceptedTerms`, `TermsAcceptedAt`, `TermsAcceptanceOrderId`), and this page names those same editions above the CTA. Before it, a concluded contract left no evidence of its own terms — the bank's request for «чинні договори з клієнтами» could not be answered even in principle. Reading that record back is deliberately NOT on this surface: it is seller-side evidence, not buyer-side UI.
- **#4917 (done)** — the seller-side read #4890 deferred now has a home: the platform operator's own ledger (`/platform/subscriptions`, `docs/ui/pages/platform/subscriptions/spec.md`), a collapsed «Договір» disclosure per row. Reachable without an identifier the operator doesn't already have, and without touching the database — the row IS the identifier. A subscription with no acceptance (a historical row, or the grandfather backfill) shows no disclosure at all, which is an honest absence, not a defect.
- **#4402 / pricing catalogue** — the full capabilities × plans grid (mockup, all three tiers, feature-by-feature comparison) is still unbuilt; this page still shows the Pro feature list + the two purchase cards, not the grid.
- **#3184** — billing account (manage/cancel/invoices) and the downgrade flow are a sibling surface, not this one.
- **Public marketing instance** — the same capabilities × plans component may later back a `[AllowAnonymous]` landing route; keep the comparison rendering reusable. `/pricing` (`PricingPage.razor`) stays the anonymous, non-purchasable instance — explicitly untouched by #4477 per the owner's 2026-08-26 instruction.
- **#5366 (done)** — the capability list matched neither the shipped gates nor `/pricing`: it named Shop (removed from Pro's offer by #4894) and omitted online payments (the gate that routes visitors here in the first place, #4337). Corrected to the same two-capability set as `/pricing`, online payments first (§Pro capability list above); `Plans.PageTitle`/`ComingSoon`/`PurchaseAria` no longer speak in ladder-of-plans language (DEC-093), and `ComingSoon` no longer renders to a visitor who is offered nothing to buy.
