# Pricing (`/pricing`) — page spec

| field | value |
|---|---|
| **Route** | `/pricing` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/PricingPage.razor` |
| **Layout** | `LandingLayout` (banner: wordmark, nav, auth keys, `FlowLanguageSwitcher` — #3612) |
| **Auth** | anon (`@attribute [AllowAnonymous]` — `Components/Pages/_Imports.razor` authorizes by default) |
| **Archetype** | Public-Marketing ([`../ARCHETYPES.md`](../ARCHETYPES.md)) |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | TRC-PACKAGING-001 → [`../../blueprints/packaging-pricing-entitlement-ux.md`](../../blueprints/packaging-pricing-entitlement-ux.md) · TRC-OPEN-CORE-BOUNDARY-001 → [`../../../architecture/domain/open-core-boundary-blueprint.md`](../../../architecture/domain/open-core-boundary-blueprint.md) §2 |
| **Status** | **shipped (#4151, multi-period #4166)** — catalogue-driven; renders prices when the catalogue is configured, the honest no-price state when it is not |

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
| Price + currency (₴, UAH) + billing period | `Pricing:Plans` config | A price with no currency or period is not a price |
| Tax treatment (ПДВ / без ПДВ) | `Pricing:Merchant.TaxNote` | Stated, not inferred |
| Moment of delivery | copy (`Pricing.Delivery.*`) | A digital service: access opens immediately on payment |
| Refund terms | copy + link to the refund page | Card refunds go back to the same card |
| Accepted cards + 3-D Secure + who holds the card data | copy (`Pricing.Payment.*`) | The provider handles card data, never FlowOS |
| Public offer + refund + privacy links | `/offer`, `/refund-policy`, `/privacy` | Offer/refund shipped #4160; privacy #3540 |
| Contacts | `Pricing:Merchant` config | A reachable human, not a form only |

**None of these are invented by the page.** Prices, requisites and contacts are owner-supplied
configuration (below); the free-tier capability list is the *ratified* functional boundary from
`open-core-boundary-blueprint.md` §2.

**The Pro list is the SHIPPED GATE, not that boundary — and the distinction is load-bearing here.**
`IProEntitlementQuery` gates exactly two capabilities today, Shop (#3181) and Achievements (#3182),
which is what `/admin/settings/billing/plans` has always named; `pro/` currently holds a `LICENSE`
and a `README` and no code. §2's automation axis (cross-room scheduling, bookkeeping, analytics,
white-label, integrations at scale) describes where the kernel/Pro line is *drawn*, not what is
behind it yet. The first cut of this page listed that axis and so **advertised five unbuilt
capabilities beside a price**, contradicting the in-app surface. A capability named next to an amount
is a claim the product has to answer for, and this page is read by an acquirer whose job is to ask.
Pinned by `PricingPageTests.TheProTier_ListsOnlyWhatIsActuallyGated`; when a `pro/` slice ships, that
test is the thing that fails and the copy follows it — never the reverse.

## Where the numbers come from — and what happens when they are absent

Concrete plan names, prices and free-tier thresholds are **an unratified owner decision**
(`open-core-boundary-blueprint.md` §7.2 «Values are a pricing decision — owner/product owns them»;
`packaging-pricing-entitlement-ux.md` «Concrete plan names and prices are a business/product
decision held outside this spec»). The page therefore reads a **catalogue from configuration**
(`Pricing` section → `PricingCatalogueOptions`), never a hard-coded price:

- **Catalogue configured** → the full tiers grid renders with real ₴ prices, period, and the
  disclosure block populated from `Pricing:Merchant`.
- **Catalogue absent or incomplete** → the page still renders the **ratified value comparison**
  (free = the manual right; Pro = automation / relief of operational pain) and an honest, icon+text
  «ціни оголосимо» state. It **never** shows a placeholder or fake price — the same rule the in-app
  scaffold follows (`plans/spec.md` §upgrade action: *"never a fake charge"*).

A price the site cannot substantiate is worse than no price on an acquirer-reviewed surface: the
reviewer checks that what the page promises matches what the checkout charges.

### Multi-period pricing (#4166)

`Pricing:Plans` may carry more than one entry for the same plan key — one per billing period
(`month` / `sixMonth` / `year`), read via `PricingCatalogueOptions.FindPlans(key)`. This is the same
tier priced differently by commitment length, not a second tier: the capability list, the tier note
and the disclosure block below stay singular regardless of how many periods are configured.

- **One priced period configured** (today's default: Pro at 500₴/month) → renders exactly as before
  #4166, a single `.pr-price` line.
- **More than one priced period configured** → renders a stacked `.pr-price-list` inside the same
  card — one `.pr-price-option` row per period — instead of duplicating the card per period.
- The free tier is not expected to carry more than one period; the page renders its first configured
  entry only.

## Component inventory

Public-Marketing archetype — custom public sections, no admin chrome, no nav-dock (the shell's dock
is for authenticated surfaces only, `page-canon.md` §1). Composes:

- **Header** — h1 + lead (what is sold, and to whom).
- **Tier cards** — one card per plan; the free tier is marked as *permanent*, not as a trial
  (Constitution II.5 — the kernel is open forever). Wide: side-by-side; narrow: stacked, free first.
- **Capability list** per card — icon + text, `FlowIcon` at the Small optical tier.
- **Disclosure block** — definition rows (seller, requisites, currency, delivery, refunds, cards).
- **FAQ-style notes** — reuses the landing's `.lp-*` primitives (`wwwroot/css/app.css`), no new
  button or link pattern.

Nothing bespoke: no new component enters the closed vocabulary for this page.

## Required states

| State | Handling |
|---|---|
| `ready` (catalogue configured) | Tiers with ₴ prices + period; disclosure block populated |
| `ready` (no catalogue) | Ratified free/Pro value comparison + icon+text «ціни оголосимо»; CTA = register |
| `ready` (partial merchant data) | Every disclosure row that has no value is **omitted**, never rendered empty or with a dash — an empty requisites row reads to a reviewer as a missing entity |
| `loading` | Not applicable — the catalogue is options-bound configuration, resolved synchronously at render; no async region, so no skeleton (a skeleton that never shows is dead markup) |
| `error` | Not applicable for the same reason — a malformed catalogue fails validation at startup, not at render |
| `permission-denied` | Not applicable — anonymous |

## Behaviour

- **Primary action:** «Почати безкоштовно» → `/account/sign-in?mode=register`. One primary; the Pro
  card's action is secondary (contact/наміри), because **no checkout exists yet** (#3180 billing
  lifecycle is unbuilt) and a CTA that cannot charge must not look like one that can.
- **Locale:** `FlowLanguageSwitcher` comes from `LandingLayout`'s banner — the page adds nothing and
  must not add a second switcher (AC #4 of #4151 is satisfied by the layout, verified by test).
- **Responsive:** mobile-first. 390px = one column, free tier first, CTA in the thumb third;
  ≥768px = tiers side by side. Touch targets ≥44px; body ≥16px.
- **Theme:** inherits `<html data-theme>` (`theme.js`) like every public page; the page defines no
  theme carrier of its own (`LandingLayout.razor` lines 6-13).
- **SEO:** registered in `SEO/SitemapEndpoints.cs`; `<PageTitle>` + meta description via
  `PublicResource`.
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

- **The Pro tier is priced against two capabilities, not the blueprint's axis** — see above. Any
  price set today must be justifiable by Shop + Achievements alone. Raising it as `pro/` fills is a
  decision with its own consequence (existing subscribers), not a free move.
- **Owner-supplied catalogue** — until `Pricing:Plans` is configured in the deployed environment the
  page ships its honest no-price state. Prices, requisites and contacts are the owner's to provide
  (`open-core-boundary-blueprint.md` §7.2 remains open).
- **Multi-period Pro pricing shipped** (#4166) — Pro now carries month/sixMonth/year entries
  (500₴ / 2500₴ / 5000₴, owner-supplied 2026-08-18) rendered as a stacked period list.
- **Public offer / refund pages shipped** (#4160, [spec](../privacy/spec.md)) — `/offer` and
  `/refund-policy`. **Contacts shipped** (#4161, [spec](../contacts/spec.md)) — neither is a gap any
  longer, listed here only until this backlog entry is next revised.
- **`/terms` names an entity now** — `Legal/terms-of-service.uk.md` §«Юридична особа оператора» named
  the entity as «зараз створюється» until #4160 replaced it with the actual operator (ФОП Михальченко
  Данило Геннадійович) and a link to `/contacts` for requisites.
- **Shared public footer** — `Home.razor` owns the only full footer; every other public page
  improvises. Extraction is a standing UI debt, not this issue.
- **Shared `.lp-btn` touch target is ~38px, below the 44px floor** — `wwwroot/css/app.css` gives the
  landing key `padding: 9px 14px` at `--text-md`, so every CTA on every public page (this one
  included) is under the ergonomics minimum on touch. It is a shared primitive predating this page,
  and raising it here alone would make `/pricing` the only public surface with a different key
  height — a global fix, filed separately rather than smuggled into this diff.
- **`#our-thesis-soon` / `#open-source-soon`** — the two remaining `data-coming-soon` footer anchors
  are untouched here; only Pricing becomes real.
