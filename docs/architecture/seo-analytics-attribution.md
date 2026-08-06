# SEO, Analytics, and Attribution

Trace IDs: TRC-SEO-001, TRC-ANALYTICS-001
Related: #340

## Purpose

Define the growth architecture for FlowOS public properties and tenant public pages: search indexing (SEO), web analytics, attribution, and conversion measurement. This is **growth/marketing** analytics — distinct from the in-product **business** reporting owned by `reporting-and-analytics.md` (studio dashboards/metrics). The public-page SEO *UX* is owned by `docs/ui/blueprints/public-storefront-discovery-ux.md`; this document owns the strategy and the platform plumbing.

## Boundaries

- Growth analytics (visitors, funnels, attribution) is separate from studio business reporting (`reporting-and-analytics.md`) and from platform billing/revenue reporting (`docs/ui/blueprints/billing-subscription-ux.md`).
- Tenant data isolation holds: cross-tenant visitor data is never combined; per-tenant public properties are measured within their own scope where applicable.
- All third-party tags load **only after** the matching cookie consent is granted (consent owned by `docs/ui/blueprints/privacy-consent-legal-ux.md`); no analytics/marketing script runs pre-consent.

## SEO Architecture

- **Indexing model:** public pages (platform marketing + tenant storefronts/content) are indexable; authenticated app routes are excluded. Canonical URLs follow the tenant public-namespace slug structure (`content-hub-ux-blueprint.md`).
- **Sitemap:** `/sitemap.xml` is generated **per request** from the live public surface — one flat
  `urlset`, no per-tenant sections and no regeneration step, so there is nothing to invalidate on a
  content change. What it advertises, and the predicate behind each enumeration, is ratified in
  `docs/ui/page-canon.md` §6 (#3726). A studio appears only if the public catalog would also list it:
  the listability rule lives in one place and both surfaces read it, because an opt-in honoured by one
  public surface of two is not an opt-in.
- **Robots:** a robots policy allows public pages and disallows app/admin/auth paths
  (`/admin/`, `/api/`, `/account/`, `/s/*/book/`) and points crawlers at the sitemap. **Per-tenant
  indexing opt-out is NOT implemented** — `RobotsTxtEndpoints` reads no tenant setting; the sitemap's
  listability predicate is the only thing that currently keeps a studio out of search.
- **Structured data:** offerings expose schema.org markup (Organization/LocalBusiness, Service, Event) so they are eligible for rich results.
- **Social previews:** public/shareable URLs carry Open Graph + Twitter card metadata for branded link previews (shareable-link UX in `public-storefront-discovery-ux.md`).
- **Webmaster tools:** Google Search Console and Bing Webmaster verification + sitemap submission are supported via site-level configuration.

## Analytics Architecture

- **Tagging:** a single tag layer (Google Tag Manager) loads GA4 and any marketing tags, gated behind consent. GTM/GA4 IDs are configuration, not hard-coded.
- **Consent-aware:** tags initialize in a denied-by-default consent state and upgrade only for the categories the visitor accepted (Consent Mode pattern); essential measurement never carries personal identifiers without consent.
- **Tenant context:** public-page analytics tag the active tenant so a studio can see its own public-property metrics without seeing others'.
- **No PII leakage:** never send emails, tokens, tenant secrets, or raw identifiers to analytics; follow data minimization (`privacy-and-compliance.md`).

## Conversion Events

A small, stable set of named conversion events measured consistently across properties:

| Event | Meaning |
|---|---|
| `view_storefront` | A public storefront/offering page viewed |
| `begin_booking` | Booking flow entered from a public surface |
| `complete_booking` | Booking confirmed (param `pay`: `direct` \| `online_return`) |
| `signup_complete` | Registration completed |
| `generate_lead` | Locale-density conversion-form lead captured (param `source`: `conversion_form`) |
| `start_trial` / `subscribe` | Plan funnel (ties to packaging/billing) |

- Events are defined once (a shared taxonomy) and emitted by the relevant surfaces; names are stable to keep historical comparability.

### Emission mechanism (#2636)

Events are pushed to `window.dataLayer` via `window.flowosAnalytics.track(name, params)` (`wwwroot/js/gtm-loader.js`). Two declarative triggers, both structural (never keyed on localized text), so a surface emits without inline script (CSP):

- **`[data-track-event="<name>"]`** on a rendered element — fired once when it appears (initial scan + a `MutationObserver`, so it works for both static-SSR pages and interactive Blazor states that render after a circuit update). Optional `data-track-*` attributes become event params.
- **`?fos_evt=<name>`** on a URL — for server-side redirects that can't render a marker on the landing page (registration → the disciplines gate). Fired once, then stripped from the URL so a refresh can't re-fire.

Current emitters: `complete_booking` + `begin_booking` (`Public/BookingPage`), `generate_lead` (`Public/ConversionFormPage` success), `signup_complete` (`/account/register` redirect). `view_storefront` / `start_trial` / `subscribe` remain to be wired as those surfaces are instrumented.

**Consent gate.** `dataLayer.push` is always safe — it is a plain array append. GTM is loaded (and therefore any event delivered to GA4) **only after** the visitor grants analytics consent (`flowos:consent-changed`, from the consent banner #3340); before that, events queue in `dataLayer` and are never sent. Default is denied (Consent Mode).

## Attribution Model

- **First-touch + last-touch** captured via UTM parameters and referrer on entry, persisted for the session and through to conversion (signup/booking/subscribe).
- Attribution data is stored with the converting record where it has business value (e.g. which campaign drove a signup) within consent limits.
- Funnel measurement chains the conversion events above (storefront → begin_booking → complete_booking; landing → signup → subscribe) for drop-off analysis.

## Tenant Discovery Considerations

- Tenant storefronts are individually indexable and shareable so a studio can be found directly; the platform aggregates discovery without forcing tenants into a marketplace (scope guard: no full marketplace per project constraints).

## Implementation Status

| Task | Status |
|---|---|
| Sitemap + robots generation | ✅ Done (#739) |
| Structured data (JSON-LD) and Open Graph on public pages | ✅ Done (#739, #740) |
| NAP consistency and GBP deep-link integration | ✅ Done (#741) |
| Consent-gated GTM/GA4 tag layer with Consent Mode | 🔧 Code shipped (#2636) — cookie-consent banner (#3340) + `gtm-loader.js` (loads GTM only post-consent, Consent Mode default-denied), container id per-env config. **Live GA4 DebugView / GTM Preview verification pending** (needs the published GTM container + GA4 property; staging carries `GTM-PD358J4X`). |
| Shared conversion-event taxonomy and funnel emission | 🔧 Code shipped (#2636) — taxonomy above emitted from booking (begin/complete), conversion-form (`generate_lead`), signup (`signup_complete`). `view_storefront`/`start_trial`/`subscribe` still to wire. Live verification pending with the row above. |
| UTM/referrer attribution persisted to converting records | ✅ Done (#2634) — first-touch only; last-touch and the GTM/GA4 tag layer remain pending (#1314 siblings) |
| Search Console / Bing verification + sitemap submission | ⏳ Pending |

See `docs/architecture/seo-geo-local-discovery-guide.md` for the SEO/structured-data implementation details.

## References

- `docs/architecture/reporting-and-analytics.md` (business reporting — distinct)
- `docs/architecture/privacy-and-compliance.md`
- `docs/architecture/search-strategy.md`
- `docs/ui/blueprints/public-storefront-discovery-ux.md`
- `docs/ui/blueprints/privacy-consent-legal-ux.md`
- `docs/ui/blueprints/settings-ux.md`
- `docs/ui/blueprints/packaging-pricing-entitlement-ux.md`
