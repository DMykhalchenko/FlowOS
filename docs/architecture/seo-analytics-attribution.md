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
- **Sitemap:** a generated sitemap (per-tenant sections) lists indexable public URLs; regenerated on content change.
- **Robots:** a robots policy allows public pages and disallows app/admin/auth paths; per-tenant indexing opt-out is honored (tenant SEO setting, `settings-ux.md`).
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
| `complete_booking` | Booking confirmed |
| `signup_start` / `signup_complete` | Registration funnel |
| `start_trial` / `subscribe` | Plan funnel (ties to packaging/billing) |

- Events are defined once (a shared taxonomy) and emitted by the relevant surfaces; names are stable to keep historical comparability.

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
| Consent-gated GTM/GA4 tag layer with Consent Mode | ⏳ Pending |
| Shared conversion-event taxonomy and funnel emission | ⏳ Pending |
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
