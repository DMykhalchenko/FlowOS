# SEO, Structured Data & Local Discovery — Architecture Guide

Trace IDs: TRC-SEO-001
Related: `docs/architecture/seo-analytics-attribution.md`, `docs/operations/seo-geo-discovery-guide.md`
Epic: #735

---

## Overview

This document describes the technical implementation of SEO, structured data (JSON-LD), and local discovery features for FlowOS public studio pages. All features are fully tenant-scoped — each studio has independent SEO metadata and schema output.

---

## 1. Technical SEO Foundation

**Languages (DEC-412):** Ukrainian at the root, English under `/en/` where the page's main text exists in English, `hreflang` + `x-default` on every page and in the sitemap; Russian only as `alternateName` of places. Mechanism: `localization.md` § *Public surfaces: language in the URL*.

**Status:** Implemented (#739)

### Meta tags and Open Graph

Every public page (`/s/{slug}/classes`, `/s/{slug}/book/{id}`, practitioner profile) renders:

- `<title>` — unique, descriptive per page
- `<meta name="description">` — 150–160 character page summary
- Open Graph tags: `og:title`, `og:description`, `og:url`, `og:type`
- Twitter card tags: `twitter:card`, `twitter:title`, `twitter:description`
- `<link rel="canonical">` — prevents duplicate-content penalties on paginated/parameterized URLs

These are rendered in `<HeadContent>` blocks inside the Blazor page components.

### Sitemap and robots.txt

- **Sitemap** — `GET /sitemap.xml` is generated on-demand from all active tenants' public URLs. Each tenant gets its own `<url>` section with per-page `<loc>` and `<lastmod>`. Implementation: `src/Web/FlowOS.Web/SEO/SitemapEndpoints.cs`.
- **robots.txt** — `GET /robots.txt` allows public pages, disallows `/admin`, `/api`, `/account`, and `/connect` paths. Points crawlers to `/sitemap.xml`. Implementation: `src/Web/FlowOS.Web/SEO/RobotsTxtEndpoints.cs`.

---

## 2. Structured Data (JSON-LD)

**Status:** Implemented (#740)

### Schema builder

All JSON-LD is produced by `src/Web/FlowOS.Web/SEO/JsonLdSchemas.cs`. Methods are purely functional (no state, no side-effects) and return serialized JSON strings for injection into `<script type="application/ld+json">` tags.

### Schema types in use

**DEC-413 (2026-11-16) amends this table:** `Event` only on a single event's own page; space offers via `makesOffer`; `amenityFeature`; space ↔ teacher `@id` links; `inLanguage`; district `containedInPlace` city with `alternateName`; `Article.datePublished`. Read DEC-413 before changing `JsonLdSchemas.cs`.

**Built so far (layer 1 of DEC-413, #10476):** lists (`EventList`, the catalogue, a teacher's page) are an `ItemList` of named `ListItem`s leading to the space's `/s/{slug}/classes` — no `Event` objects, no `/book/` address; the memberships and the first-class offer are `makesOffer` on the business `@id` (`MembershipOffers(businessId, …)`); a guide's `Article` carries `datePublished` (front matter key `first_published`, nothing invented when absent) and `publisher` → `/#organization`; `inLanguage` is the request's UI culture on `WebSite`, `Article` and `ProfilePage`; `Organization.sameAs` is `PublicSocialLinksOptions.Configured` (the footer's source) and `contactPoint` comes from `PlatformContactFacts` (the source `/contacts` renders from).

**Layer 2 of DEC-413 (items 4, 5, 7):** `SportsActivityLocation` carries `amenityFeature` (`LocationFeatureSpecification`, `value: true`) for what the space stated — the generator (with its hours), the shelter (with its minutes), showers, mats and props, step-free access — read from the same conditions the page's «Умови» draws (`AmenityFeatureFact`; an own free-text entry is never read into markup); `employee` lists the teachers the page shows publicly by `/p/{slug}#person` (`JsonLdSchemas.PersonId`, the id the teacher's own page gives); the district is an `AdministrativeArea` with `containedInPlace` → `City`, both with the other names from the place-name table. The teacher's side (`knowsAbout`, `affiliation`, `image`, `sameAs`) was already there.

| Schema type | Where emitted | Key fields |
|---|---|---|
| `LocalBusiness` | Studio classes page, studio profile | `name`, `url`, `address.streetAddress`, `address.addressLocality`, `telephone`, `hasMap` |
| `Person` | Practitioner public profile | `name`, `url`, `knowsAbout` (disciplines) |
| `Event` | Bookable slot detail | `name`, `startDate`, `endDate`, `url`, `organizer` |
| `BreadcrumbList` | All public pages | `position`, `name`, `item` |
| `ItemList` (Service) | Studio classes page | `name`, `provider` |

### Omission rule

Schema properties are omitted (not emitted as empty strings) when the underlying data is null or blank. This prevents validation errors in Google Rich Results Test. Enforcement: `JsonLdSchemas.LocalBusiness` only adds `address`, `telephone`, and `hasMap` properties when the respective values are non-null.

---

## 3. Local Discovery — NAP & Google Business Profile

**Status:** Implemented (#741)

### NAP data model

NAP (Name, Address, Phone) fields live on the `Tenant` aggregate in the Platform module:

```
Tenant.Name               — always set (required at creation)
Tenant.StreetAddress      — nullable; set via UpdateStudioSettings
Tenant.AddressLocality    — nullable; set via UpdateStudioSettings
Tenant.Telephone          — nullable; set via UpdateStudioSettings
Tenant.GoogleBusinessProfileUrl — nullable; validated to maps.google.com or maps.app.goo.gl
```

Persistence: `platform.tenants` table, columns `street_address`, `address_locality`, `telephone`, `google_business_profile_url` (all nullable varchar).

### NAP consistency guarantee

The `LocalBusiness` schema is built from the same `Tenant` entity that is used to render the visible page content. There is no separate store for schema data — NAP is always consistent between the rendered page and the schema output.

### GBP deep-link

When `Tenant.GoogleBusinessProfileUrl` is set, the studio public page renders a "View on Google Maps" CTA link and includes `hasMap` in the `LocalBusiness` schema. When not set, both are omitted.

### Studio settings admin UI

Path: `/admin/settings/studio`  
Component: `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/StudioSettingsPage.razor`

The page exposes:
- NAP field editor (street address, locality, phone)
- GBP URL field (validated)
- NAP completeness indicator — highlights missing required fields (name, address, phone) with inline prompts

### Validation

GBP URL is validated in the domain (`Tenant.UpdateStudioSettings`) against the allowed host set: `maps.google.com` or `maps.app.goo.gl`. Invalid URLs throw `"tenant.invalid_gbp_url"`.

---

## 4. Tenant Isolation

All SEO features are fully tenant-scoped:

- Meta tags and schema are built per-request from the requesting tenant's data.
- Sitemap sections are per-tenant and only include a tenant's own public URLs.
- NAP and GBP data is stored on the `Tenant` entity and scoped by `TenantId`.
- No cross-tenant SEO metadata leakage is possible by construction — each page component resolves its tenant from the slug in the URL.

---

## 5. Extension Points

### Adding a new schema type

1. Add a static method to `JsonLdSchemas.cs` returning a JSON string.
2. Inject the schema tag into the relevant Blazor page's `<HeadContent>` block.
3. Pass only non-null properties; omit empty fields.

### Adding new NAP fields

1. Add the property to `Tenant` (domain layer) with `UpdateStudioSettings` method.
2. Map the column in `PlatformDbContext` and generate an EF migration.
3. Extend `StudioNapProfile` in `PublicScheduleClient.cs` and `StudioSettingsDto` in `StudioSettingsClient.cs`.
4. Add the property to `JsonLdSchemas.LocalBusiness` if it maps to a schema.org field.

---

## References

- `src/Web/FlowOS.Web/SEO/` — all SEO web layer code
- `src/Modules/Platform/FlowOS.Modules.Platform.Domain/Tenants/Tenant.cs` — NAP domain model
- `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/StudioSettingsPage.razor` — admin UI
- `docs/architecture/seo-analytics-attribution.md` — SEO strategy and analytics architecture
- `docs/operations/seo-geo-discovery-guide.md` — tactical SEO/GEO implementation guide
