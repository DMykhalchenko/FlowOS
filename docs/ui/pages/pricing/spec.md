# Pricing (`/pricing`) — page spec

| field | value |
|---|---|
| **Route** | `/pricing` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Public/PricingPage.razor` |
| **Layout** | `LandingLayout` (banner: wordmark, nav, auth keys, `FlowLanguageSwitcher` — #3612) |
| **Auth** | anon (`@attribute [AllowAnonymous]` — `Components/Pages/_Imports.razor` authorizes by default) |
| **Archetype** | Public-Marketing ([`../ARCHETYPES.md`](../ARCHETYPES.md)) |
| **Board** | `canvas/Pricing.html` (1440) and `canvas/PricingPhone.html` (390) — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-PACKAGING-001 → [`../../blueprints/packaging-pricing-entitlement-ux.md`](../../blueprints/packaging-pricing-entitlement-ux.md) · TRC-OPEN-CORE-BOUNDARY-001 → [`../../../architecture/domain/open-core-boundary-blueprint.md`](../../../architecture/domain/open-core-boundary-blueprint.md) §2 |
| **Status** | **shipped (#4151, multi-period #4166, online-payments capability + DEC-088 correction #4402, catalogue-vs-charge agreement #4556, pricing by payer #4572)** — catalogue-driven; renders prices when the catalogue is configured, the honest no-price state when it is not, and refuses to boot on a catalogue that contradicts the charged price |

## Purpose

The **public** instance of the comparison surface the pricing blueprint calls for: *"The product
describes plans on a comparison surface (capabilities × plans) used both publicly (marketing) and
in-app (upgrade)"* (`packaging-pricing-entitlement-ux.md` §Plan & Package Model). It replaces the
landing footer's `#pricing-soon` placeholder — an anchor with a JS no-op click-guard
(`landing-reveal.js`, #3976) — with a real destination.

It sells **one thing: the FlowOS platform subscription** (studio/practitioner → FlowOS). It is
**not** about a studio's own prices for its clients: platform billing and studio↔client payments are
separate by a hard project rule (`saas-readiness.md` §Payments and Billing Separation), and the page
says so out loud, because an acquirer reviewing the site must be able to tell in one read who the
seller is and what is being sold.

Sibling: `/admin/settings/billing/plans` ([spec](../admin/settings/billing/plans/spec.md)) is the
**in-app** instance — entitlement-aware, reached from the in-ring «Розблокувати Pro» affordance.
This page is anonymous and entitlement-blind; its CTA is «почати безкоштовно» (register), never a
checkout.

## Acquirer-review contract (#4151, owner-directed)

The page is also the merchant-disclosure surface a Ukrainian acquirer checks before enabling card
payments (Monobank's request, LiqPay/Privat next). That review asks the site to answer, without
ambiguity: *who sells, what is sold, for how much, in what currency, when the service is delivered,
how money comes back, and who to contact.* The page therefore carries — below the comparison — a
**disclosure block**:

| Disclosure | Source | Why |
|---|---|---|
| Seller identity + requisites | `Pricing:Merchant` config | The reviewer must find the legal entity, not a brand |
| Price + currency (₴, UAH) + billing period | `Pricing:Plans` config | A price with no currency or period is not a price. A UAH amount is written by `PublicPriceDisplay.Format` — «5 000 ₴», thousands and the sign joined by non-breaking spaces (#8437); another currency keeps its ISO code |
| Tax treatment (ПДВ / без ПДВ) | `Pricing:Merchant.TaxNote` | Stated, not inferred |
| Moment of delivery | copy (`Pricing.Delivery.*`) | A digital service: access opens immediately on payment |
| Refund terms | copy + link to the refund page | Card refunds go back to the same card |
| Accepted cards + 3-D Secure + who holds the card data | copy (`Pricing.Payment.*`) | The provider handles card data, never FlowOS |
| Public offer + refund + privacy links | `/offer`, `/refund-policy`, `/privacy` | Offer/refund shipped #4160; privacy #3540 |
| Contacts | `Pricing:Merchant` config | A reachable human, not a form only |

**None of these are invented by the page.** Prices, requisites and contacts are owner-supplied
configuration (below); the free-tier capability list is the *ratified* functional boundary from
`open-core-boundary-blueprint.md` §2.

## The tiers — ONE paid subscription, three billing periods (#4402)

There are two *price points* — free and **Pro** — drawn since #7567 as three columns (**Учень · Без Pro · Pro**, DEC-309: the student is always free, so it gets its own column, and the free teacher/space column is **Без Pro**). Pro's 500 ₴ / 2700 ₴ / 5000 ₴ are the **month, six-month
and year prices of the same subscription** (the #4166 stacked period list), and it unlocks online
payments and online classes (and Shop, once it is sellable) **together**.

**This corrects DEC-088, which read those three numbers as three cumulative tiers** (Старт 500 /
Розвиток 2500 / Бізнес 5000, each monthly) and was ratified on that reading. The owner corrected it on
2026-08-26; the decision log carries the correction. What settles it is not a preference between two
readings — **the code had never once behaved the way DEC-088 described**:

| DEC-088 said | The code does | Where |
|---|---|---|
| Each tier unlocks strictly more than the one below | Every gate is **plan-agnostic** — `IsProAsync` → `Subscription.GrantsPro` reads `Status` and never `Plan` | `ShopAdminClient`, `ProEntitlementEndpointFilter` (Shop), `PaymentProviderConnectionsClient` |
| Розвиток costs 2500 ₴/month | Renewal charged **500 ₴ flat for every plan**, regardless of the period bought — **fixed by #4531/DEC-093**: renewal now prices by the subject's own `BillingPeriod` (`SubscriptionPlanPricing.PriceFor`), matching the period purchased. `PlatformBillingOptions.MonthlyPriceUah` is removed. | `InitiateSubscriptionChargeCommand` |
| A tier-rank check enforces the ladder | `GrantsAtLeast` / `IsAtLeastAsync` (#4476) has **zero call sites** | grep, control: `IsProAsync` has 29 |

So a page rendering three tiers would have contradicted the charge on the one surface whose stated
purpose is that the page and the charge agree — the defect this spec's own Pro-list paragraph was
already pinned against, reintroduced from the top.

### What Free's client-base capability actually delivers (DEC-097, #4576)

The free tier's «зв'язок з учнями» line is worded to match what `TeacherClientAct`
(`Relationships.Domain`, DEC-097, shipped #4546) actually hands a teacher: a durable, teacher-owned,
tamper-evident **record that a relationship was built** — who they taught, since when, how often,
across how many studios — that survives leaving any given studio, plus a reconnection path once the
client independently registers on the platform. It is **not** a raw exportable contact list: handing a
teacher a studio's GDPR-consented client contact data with neither the studio's nor the client's own
consent would be the anti-capture doctrine (DEC-032) applied in the other direction — the same rule
`open-core-boundary-blueprint.md` §2 already draws for the platform/studio boundary, here drawn between
teacher and studio instead. The prior copy («вивантажується за запитом» / "exportable on request")
claimed exactly the mechanism DEC-097 ruled out and is corrected here. `Pricing.Free.Cap2` (uk/en) and
the two `mockup.html` occurrences carry the correction; `Home.FaqA7`/`Home.HeroNote` on the landing page
carry the same correction for the equivalent claim there (`docs/ui/pages/index/spec.md`).
`Home.FaqQ3`/`Home.FaqA3` — "what happens to my students if I leave a studio" — were reviewed against
this decision and already speak in the accurate terms (profile, history, Довіра travel with the
teacher; never a raw list), so they are unchanged. `Home.HeroNote`'s own-data-export promise is generic
(any person's own account data) and never names a student list, so it is unchanged too.

### What Pro actually unlocks

| Capability | The gate that makes it true |
|---|---|
| **Online payments** — connect LiqPay or Monobank | `PaymentProviderConnectionsClient.IsProAsync` → `PaymentsSettingsBody`, on `PaymentProviderRail.IsOnline` (#4337) |
| **Online classes** — a class with a room link (Zoom, Meet, Jitsi…) instead of an address; the link is visible only to booked clients | `CreateScheduleSlotHandler` / `CreateSlotSeriesHandler` (`EnsureOwnerIsProAsync`, `platform.pro_required`, #6978/DEC-163) and the default format/link save in «Заняття» (`SetTenantClassDefaultsCommand`, `SetPractitionerClassDefaultsCommand`) |

**Achievements are free (#6960, DEC-173).** The Pro gate on Gamification was lifted by the owner: points,
achievements and the leaderboard accrue and read for every studio, and the page does not sell them.

**Online classes — what the line covers and does not.** Under Pro: *creating* an online class (single or
series) and saving the default format/link; the owner of a studio pays for a studio, a studio-less teacher
for their own Pro (never «Pro if either is»). NOT under Pro: booking an existing online class, cancelling,
paying, the owner viewing or repairing the link; after Pro lapses existing online classes stay online and
bookable — only new creation is refused. A live one-seat «Індивідуальне» online session is included
(DEC-171). The page must NOT promise: recordings / on-demand, private 1:1 booking by availability (#5443),
hybrid format, automatic room creation (FlowOS neither opens nor verifies the link), or regular/recurring
online templates (no screen creates a `RecurringSchedule` yet).

**Shop is gated but not listed here (#4894).** `ShopAdminClient` (#3181) is built and entitlement-checks
correctly, but two things outside the code block a Pro subscriber from actually using it today: Shop has
no public-facing surface (#4765 open) and a card checkout is blocked by the fiscalization gate
(`docs/domain/shop.md:89` — a sale without a wired ПРРО path is a fiscal violation for the *selling
tenant*, not FlowOS). A capability the page cannot substantiate must not sit beside a price it justifies
(the acquirer-review contract above), so Shop returns to this table and to the Pro card once both land.
The Pro card's «Pro росте разом із продуктом» line covers that future return — Shop is inside
the Pro price boundary already, only blocked on the two prerequisites above — but it does **not** cover
everything the product ever automates (see the boundary below).

**Online payments is #4402's real content.** The gate shipped with #4337 and the page never listed it,
so the page *under-sold* the tier it was pricing — the mirror of the defect it is careful about, and
the harder one to notice, because nothing on screen looks wrong.

**Online means the RAIL, not payment acceptance.** `PaymentProviderRail.IsOnline` is true for Monobank
and LiqPay and **false** for PrivatBank's «Термінал»: paying at the studio stays free (owner ruling on
the #4337 PR), so the terminal's connect action is never gated. The free card therefore names the
terminal explicitly — without that line, «онлайн-оплати» beside 500 ₴ reads as *"you must pay to accept
cards at all"*, which is false and is exactly the kind of claim this page exists not to make.

**Pro carries an «Усе з безкоштовного, плюс:» line** above its capability list rather than restating
the free rows — a card that re-lists six inherited rows reads as six *more* things.

**The tier lists are the SHIPPED GATE, not the long-term boundary — and the distinction is load-bearing here.**
`IProEntitlementQuery` gates three capabilities today — the online payment-provider connect (#4337), online-class creation (#6978),
online classes (#6978) and Shop (#3181; Achievements left in #6960) — which is what `/admin/settings/billing/plans` has always
named; `pro/` currently holds a `LICENSE` and a `README` and no code. §2's automation axis (cross-room scheduling, bookkeeping, analytics,
white-label, integrations at scale) describes where the kernel/Pro line is *drawn*, not what is
behind it yet. The first cut of this page listed that axis and so **advertised five unbuilt
capabilities beside a price**, contradicting the in-app surface. A capability named next to an amount
is a claim the product has to answer for, and this page is read by an acquirer whose job is to ask.
Pinned by `PricingPageTests.TheProTier_ListsOnlyWhatIsActuallyGated`; when a `pro/` slice ships, that
test is the thing that fails and the copy follows it — never the reverse.

**The growth promise is bounded, not withdrawn (#5043).** The Pro card's original line, «Pro росте в
міру появи автоматизації», read literally committed Pro to every future automation the product ever
gains — including capability the product intends to sell as separate modules rather than fold into the
Pro price (see epic #5032 for the third-party side of that surface). That was a wider promise than the
product intends to keep, made on the one page an acquirer reads as the offer. The promise itself is not
withdrawn: what Pro includes today keeps growing as the gates in the table above grow. The rewritten
line, «Pro росте разом із продуктом… Деякі просунуті можливості вийдуть окремими модулями — поза ціною
Pro» (`Pricing.Pro.Growing`), and the metadata line, «…і Pro — за автоматизацію, яку він уже дає»
(`Pricing.MetaDescription`), say the same bounded thing: Pro's growth is real, but a capability sold as
a separate module is still an automation gain, just not one Pro's price covers. Written by
`flowos-content-author`, not improvised here.

## Where the numbers come from — and what happens when they are absent

Concrete prices are an **owner decision** — ratified for the amounts by DEC-088, still owner-held for
everything around them (`open-core-boundary-blueprint.md` §7.2 «Values are a pricing decision —
owner/product owns them»; `packaging-pricing-entitlement-ux.md` «Concrete plan names and prices are a
business/product decision held outside this spec»). The page therefore reads a **catalogue from
configuration** (`Pricing` section → `PricingCatalogueOptions`), never a hard-coded price. The tier
STRUCTURE above is canon and lives in code; only the amounts and the merchant requisites are data:

- **Catalogue configured** → the full tiers grid renders with real ₴ prices, period, and the
  disclosure block populated from `Pricing:Merchant`.
- **Catalogue absent or incomplete** → the page still renders the **ratified value comparison**
  (free = the manual right; Pro = automation / relief of operational pain) and an honest, icon+text
  «ціни оголосимо» state. The notice is keyed to the **paid** tier having no price — the free tier's
  configured 0 ₴ is a fact about the kernel, not a price announcement, and must not silence it. It **never** shows a placeholder or fake price — the same rule the in-app
  scaffold follows (`plans/spec.md` §upgrade action: *"never a fake charge"*).

A price the site cannot substantiate is worse than no price on an acquirer-reviewed surface: the
reviewer checks that what the page promises matches what the checkout charges.

### The catalogue may be silent, but it may not disagree (#4556)

Owner-supplied does not mean unconstrained. `Pricing:Plans` and `SubscriptionPlanPricing.PriceFor` —
the domain table `StartSubscriptionPurchaseHandler` and `InitiateSubscriptionChargeHandler` both charge
from — were two independently edited copies of the same number with no code path between them, and they
drifted silently once: the six-month price moved 2500 → 2700 in #4402/#4531, in the domain table and in
the offer text, while nothing connected either to `appsettings.json`. #4554 turned that from a marketing
mismatch into a **contract** one — the public offer defers to this page for «the price in effect at the
moment of charge», so a stale catalogue misstates a term of the agreement a subscriber accepts.

So the rule is asymmetric, and deliberately so:

- **Omitting a paid amount stays legal** — that is the honest no-price state above, unchanged.
- **Announcing an amount that is not the charged one fails the HOST**
  (`PricingCatalogueOptions.Validate()`, same `ValidateOnStart` gate that refuses an unknown key or a
  non-UAH currency). The page never renders a price it cannot substantiate, because the host carrying
  that catalogue does not start.
- The free tier's 0 ₴ is **not** compared — it is a fact about the kernel, not an amount the checkout
  charges, and there is no domain entry to compare it against.

Three guards, each proven to fail on the drift it names: `PricingPageTests`
(`AProAmountThatDisagreesWithTheChargedPrice_IsRefused` — the validator;
`TheRenderedPrices_AreThePricesThatAreCharged` — what a visitor actually reads) and
`PricingCatalogueGuardTests` (the catalogue this repository *ships*, which neither of the other two can
see — the same reason `MessengerTemplateCatalogueGuardTests` exists).

### Multi-period pricing (#4166)

`Pricing:Plans` may carry more than one entry for the same plan key — one per billing period
(`month` / `sixMonth` / `year`), read via `PricingCatalogueOptions.FindPlans(key)`. This is the same
tier priced differently by commitment length, not a second tier: the capability list, the tier note
and the disclosure block below stay singular regardless of how many periods are configured.

- **One priced period configured** (today's shape for every tier — DEC-088 prices each tier per month)
  → a single `.pr-price` line.
- **More than one priced period configured** → renders a stacked `.pr-price-list` inside the same
  card — one `.pr-price-option` row per period — instead of duplicating the card per period.
- The free tier is not expected to carry more than one period, but the renderer is now uniform across
  tiers (#4402 replaced two hand-written cards with a loop): two `free` entries would render a stacked
  list on that card too, rather than the first entry only. Nothing configures that, and a special case
  for it would be a branch nothing exercises.

**This mechanism is what the three prices actually are.** 500 / 2500 / 5000 were configured as
month / sixMonth / year of one Pro tier when the owner supplied them (2026-08-18) — and that was
right. DEC-088 (2026-08-23) re-read them as three monthly tier prices; #4402 restored the periods.
A reader who finds the same three numbers in the decision log should trust this shape, not that one.

**The ladder steps, as of the owner's decision on 2026-08-26.** It did not: 2500 ₴/6 mo and 5000 ₴/year
priced out at an identical **416.7 ₴/month**, so a year bought nothing over six, while every comparator
steps its discount (Appointer 15%→20%, Altegio +2 mo→+6 mo, Beauty Pro 17% on the year). Six months is
now **2700 ₴** (−10%); the year stays 5000 ₴ (−16.7%, the industry's "two months free" norm).

### Pricing by payer (#4572)

The Studio subscription is the **same Pro product** at a different price, because #4537 split the price
question by PAYER rather than by feature: 500 ₴/month is honest for an independent practitioner and only
underpriced when a studio with many earners pays it. `SubscriptionPlanPricing.PriceFor` therefore keys on
`(SubscriptionSubjectKind, BillingPeriod)` — 500/2700/5000 for a Practitioner, 1500/8100/15000 for a
Studio — and both the initial capture and every renewal already read that one table.

So a payer is **not** a third card. It is the multi-period mechanism above, one axis further:

- `Pricing:Plans` entries carry a `Subject` (`practitioner` — the default — or `studio`). The key stays
  `pro`: there is still ONE paid tier, and `KnownKeys` is unchanged.
- **One payer priced** → the card renders exactly as it does today; no group label appears, because a
  label that never contrasts with anything is noise.
- **Both payers priced** → the card renders one labelled `.pr-price-group` per payer («Практик»,
  «Студія»), each holding that payer's stacked `.pr-price-list`. The **capability list, tier note,
  inherits line and disclosure block stay singular**, for the reason #4166 gave for periods and which
  holds harder here: every Pro gate calls the plan-agnostic `GrantsPro`, so both payers buy *identically
  the same capabilities*. A second card would duplicate that list to say one different number.

Why this is not cosmetic. From #4537 shipping until #4572, `/pricing` announced 2 700 ₴ for six months
while a studio buying six months at `/admin/settings/billing/plans` was charged **8 100 ₴** — and the
page's own lead calls FlowOS «платформа для практиків **і студій**», so nothing scoped that figure to
solo practitioners. #4554 makes this page the one the public offer defers to for «the price in effect at
the moment of charge», which puts a mis-quote of that size inside the agreement rather than beside it.
#4556's agreement rule now covers both payers, so the two cannot silently diverge again.

## Component inventory

Public-Marketing archetype — custom public sections, no admin chrome, no nav-dock (the shell's dock
is for authenticated surfaces only, `page-canon.md` §1). Composes:

- **Header** — h1 «Ціни» + the board's lead: «Учням — завжди безкоштовно. Викладачам і просторам — безкоштовно з лімітами; Pro знімає ліміти й відкриває онлайн-оплату.» (boards Pricing / PricingPhone, #7567).
- **Tier cards** — three, in the board's order (`.pr-tier`): **Учень** («для всіх»), **Без Pro** and **Pro** («викладач · простір»); the two free columns say «безкоштовно» in words (the catalogue's configured 0 ₴ is not drawn as a price — the free tier is *permanent*, not a trial, Constitution II.5), Pro carries the catalogue amounts and a `--cta-fill` frame. Narrow: stacked in that order, gap 14. Wide: three columns from 900px, gap 22, inside the board's 1440 frame (`.pr` to 1440 with 56px side padding).
- **Capability list** per card — icon + text, hairline rows (`.pr-cap`, 15px, padding 9px 0), `FlowIcon` at the Small optical tier. Pro's first row is «Усе з «Без Pro»»: what it builds on, as a row of the board, replacing the old inheritance line (`.pr-inherits`, removed).
- **Key** per card (`.pr-cta`) — 48px, radius 24, 14/700, as wide as the card, built as the board builds it (`flex: 1 1 0%`). component-canon §4 forbids a full-width single-action key; the board wins over the canon for what is drawn (D52-R3), and the owner is asked to confirm (see *Discrepancies*).
- **Pro footnote** (`.pr-tier-footnote`) — «Ліміти й ціна — з каталогу тарифу. Перевищення видно одразу, без блокування вже записаних.»
- **Disclosure block** — definition rows (seller, requisites, currency, delivery, refunds, cards).
- **FAQ-style notes** — reuses the landing's `.lp-*` primitives (`wwwroot/css/app.css`), no new
  button or link pattern.

Nothing bespoke: no new component enters the closed vocabulary for this page.

## Required states

| State | Handling |
|---|---|
| `ready` (catalogue configured) | Tiers with ₴ prices + period; disclosure block populated |
| `ready` (no catalogue) | All three tiers with their ratified value comparison, no amounts + icon+text «ціни оголосимо»; CTA = register |
| `ready` (partial merchant data) | Every disclosure row that has no value is **omitted**, never rendered empty or with a dash — an empty requisites row reads to a reviewer as a missing entity |
| `loading` | Not applicable — the catalogue is options-bound configuration, resolved synchronously at render; no async region, so no skeleton (a skeleton that never shows is dead markup) |
| `error` | Not applicable for the same reason — a malformed catalogue fails validation at startup, not at render |
| `permission-denied` | Not applicable — anonymous |

## Behaviour

- **Keys (#7567, the boards' labels):** «Знайти заняття» (Учень, outlined) → `/practitioners?intent=learn`; «Почати» (Без Pro, outlined) → `/account/sign-in?intent=teach` (#6673: this card is where an independent practitioner starts, so the door promises a practice and routes the new
  account to the teacher facet; a studio has its own `intent=host` entry on the landing hero; see [`../account/sign-in/spec.md`](../account/sign-in/spec.md) → *Registration intent*); «Активувати Pro» (Pro, solid `--cta-fill` — the one primary key of the page) → `/account/sign-in` (owner 2026-10-26): a checkout exists (#4477), but it is **in-app and entitlement-aware**, and this page is anonymous, so it has nobody to charge — an anonymous visitor signs in, then finds «Налаштування → Підписка» in the app. There is no `returnUrl` to the subscription tab: its place in the settings tree depends on the role (`teacher-subscription` or `space-subscription`) and a new visitor has none yet. `/bring-flowos` is the request «bring FlowOS to my space» (DEC-312), not an activation of Pro; it was the key's href until #7567 and no longer is.
- **Locale:** `FlowLanguageSwitcher` comes from `LandingLayout`'s banner — the page adds nothing and
  must not add a second switcher (AC #4 of #4151 is satisfied by the layout, verified by test).
- **Responsive:** mobile-first. 390px = one column, free tier first, CTA in the thumb third;
  ≥1024px = the three columns side by side. Touch targets ≥44px; body ≥16px.
- **Theme:** inherits `<html data-theme>` (`theme.js`) like every public page; the page defines no
  theme carrier of its own (`LandingLayout.razor` lines 6-13).
- **SEO:** registered in `SEO/SitemapEndpoints.cs`; `<PageTitle>` + `<PublicPageMeta>` (description, canonical without query, `og:*` and the default share card; #8554) copy from
  `PublicResource`. The title is `Pricing.SearchTitle` («Тарифи для студій і викладачів — FlowOS», #13866); the
  breadcrumb name is `Pricing.PageTitle` («Тарифи»).
- **Footer:** the landing footer is authored by `Home.razor`, not the layout — this page carries its
  own minimal legal-link row rather than duplicating the whole footer. That row also links `/contacts`
  ([spec](../contacts/spec.md), #4161) — the same seller requisites the disclosure block above renders,
  given their own reachable address rather than living only inside this page. Extracting a shared public
  footer is backlog, below.

## Scope boundaries (what this page is NOT)

- **Not the checkout.** No payment is initiated here; the billing lifecycle is #3180.
- **Not the billing account** (`/admin/settings/billing`, #3184).
- **Not the sole home of the public offer or the refund policy** — `/offer` and `/refund-policy`
  (#4160) carry that content at their own addresses, the same `LegalDocumentPage` pattern as
  `/privacy`/`/terms`; this page links onward to them rather than duplicating their text.
  **Not the sole home of the contacts/requisites content** — `/contacts` (#4161) now carries the same
  seller requisites at their own address; this page's disclosure block is not retired by that (an
  acquirer reading `/pricing` alone must still find them here), it links onward in addition.
- **Not entitlement-aware.** Anonymous; it never asks who is looking.

## Discrepancies / backlog

- **Pro is priced against two listed capabilities plus Shop once it is sellable, not the blueprint's
  axis** — see above. Its price must be justifiable by online payments + online classes alone until Shop
  returns; Shop's entitlement gate already exists and does not need to be raised, only unblocked
  (#4765 public surface, DEC-084/085 fiscalization path). Raising the *listed* set further as `pro/`
  fills is a decision with its own consequence (existing subscribers), not a free move.
- **Shop removed from the Pro list pending #4765 + fiscalization (#4894)** — `ShopAdminClient` gates
  correctly, but no tenant can act on the entitlement today: no public storefront to sell from, and a
  card checkout is refused without a wired ПРРО path (`docs/domain/shop.md:89`). Restore the line once
  both land, with the tenant-requirements caveat (КВЕД, ПРРО) the original wording lacked.
- **The in-app surface still sells tiers this page does not name** — `/admin/settings/billing/plans`
  offers a real LiqPay checkout for `Starter` and `Business` (#4477, built against DEC-088) while Pro
  itself has no purchase path there. With DEC-088 corrected, that whole purchase list is wrong: filed
  separately (#4531), not fixed here.
- ~~**The venue product has no price yet**~~ — **closed by #4537/#4572.** DEC-093's price question was
  resolved by splitting it by PAYER, not by raising the practitioner's: 500 ₴/month is honest for an
  independent practitioner (the level of EasyWeek Solo, ~525 ₴) and is only underpriced when a studio
  with many earners pays it. The studio-side offering landed at **1500 ₴/month** — inside the 1200–2000 ₴
  band this entry predicted — and billing can charge it (#4537), which is the condition this page set for
  naming it. It is now named (§«Pricing by payer»).
- **Owner-supplied catalogue** — until `Pricing:Plans` is configured in the deployed environment the
  page ships its honest no-price state. Prices, requisites and contacts are the owner's to provide
  (`open-core-boundary-blueprint.md` §7.2 remains open) — but a price that is provided must agree with
  the charged one (§«The catalogue may be silent, but it may not disagree», #4556).
- **Multi-period pricing shipped (#4166) and is the live shape** — Pro carries month/sixMonth/year
  entries (500₴ / 2700₴ / 5000₴; the amounts are owner-supplied 2026-08-18, the six-month figure
  re-priced 2026-08-26 so the ladder steps) rendered as a stacked period list inside one card.
- **Public offer / refund pages shipped** (#4160, [spec](../privacy/spec.md)) — `/offer` and
  `/refund-policy`. **Contacts shipped** (#4161, [spec](../contacts/spec.md)) — neither is a gap any
  longer, listed here only until this backlog entry is next revised.
- **`/terms` names an entity now** — `Legal/terms-of-service.uk.md` §«Юридична особа оператора» named
  the entity as «зараз створюється» until #4160 replaced it with the actual operator (owner-supplied
  via `Pricing:Merchant` config since #4872, never a literal name in tracked text) and a link to
  `/contacts` for requisites.
- **Shared public footer** — `Home.razor` owns the only full footer; every other public page
  improvises. Extraction is a standing UI debt, not this issue.
- **Shared `.lp-btn` touch target is ~38px, below the 44px floor** — `wwwroot/css/app.css` gives the
  landing key `padding: 9px 14px` at `--text-md`, so every CTA on every public page (this one
  included) is under the ergonomics minimum on touch. It is a shared primitive predating this page,
  and raising it here alone would make `/pricing` the only public surface with a different key
  height — a global fix, filed separately rather than smuggled into this diff.
- **"Our thesis" / "Open source"** — the two remaining `data-coming-soon` footer items were untouched
  by *this* page becoming real; #4911 later turned them from dead fragment anchors into non-interactive
  spans (see `docs/ui/pages/index/spec.md` §8).

## D35 / D34-W3 delta (DEC-309, owner 2026-10-13)

**With `Release.Platform.ProLimits` on (D52-X66, #12216 layer 11)** the page takes the board's present copy (`Pricing` / `PricingPhone`): the lead «…усе доступне безкоштовно з лімітами; Pro знімає ліміти», the «Без Pro» rows with the limits by number (online payments 20 a month; online classes 1 a week, halls 1; shop 3 products, widget on 1 site), the Pro rows «Усе з «Без Pro»», «…без ліміту», «Спробувати безкоштовно — коли захочете», and the footnote «…Почата оплата завершується завжди; після ліміту до кінця місяця учні платять на місці». Keys `Pricing.Limits.*`; flag off keeps the number-free copy below (`PricingPageTests`). The landing's «з Pro» lines wait for their boards.

Three columns on the canvas board W20-10: Учень · Без Pro · Pro. The amount of Pro stays in `PricingCatalogueOptions`. **The weekly limits are not written on the page** («з лімітами; ліміти й ціна — з каталогу тарифу») until the product enforces them (DEC-231); online card payment is named «з Pro»; `Pricing.Free.Cap6` gains monobank Tap to Phone.

### Built in #7567

The three columns, the board's texts, the amounts from the catalogue and no limit written by number are on the page (`PricingPageTests`: *NoLimitIsWrittenByNumber…* fails if a capability row carries a digit). Two lines that are **not on the boards** stay below the cards, as before, because the acquirer reads this page: «Це підписка на FlowOS…» (`Pricing.Scope` — platform billing is separate money) and «Pro росте разом із продуктом… деякі можливості вийдуть окремими модулями — поза ціною Pro» (`Pricing.Pro.Growing`, #5032). Open to the owner:

Decided by the owner on 2026-10-26:
- **Tap to Phone (DEC-309 C4):** as on the board — the free-column row reads «оплата на місці»; the old `Pricing.Free.Cap6` is gone with it.
- **Full-width key:** as on the board; the board wins over component-canon §4 for what is drawn (D52-R3).
- **«Активувати Pro»:** → `/account/sign-in` (see *Behaviour*).

Still open: **the two lines that are not on the boards** (above). The owner's rule is that nothing stays under the cards without a board — either they go onto `Pricing` / `PricingPhone` by a docs PR the owner approves, or they are removed.

