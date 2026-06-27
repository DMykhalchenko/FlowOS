# Content Hub (`/admin/content`) — page spec

| field | value |
|---|---|
| **Routes** | `/admin/content` (list) · `/admin/content/new` + `/admin/content/{Id:guid}` (editor) |
| **Planned** | instructor-presentation surface (`/admin/content/instructors`) — not yet a route |
| **Page files** | `Components/Pages/Admin/Content/{ContentHubPage,CreateContentPage,EditContentPage}.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | gate / auth |
| **Archetype** | Admin — see [`../../../archetypes.md`](../../../archetypes.md) |
| **Эталон** | TRC-CONTENT-HUB-001 |
| **Status** | dissolved from blueprint; **public rendering blocked on routing decision #4** (see [`../../../blueprints/public-storefront-discovery-ux.md`](../../../blueprints/public-storefront-discovery-ux.md)) |

> The public tenant-site rendering portion of this doc is **cross-cutting and blocked** on the public routing namespace decision (#4); it stays referenced from `blueprints/`, not dissolved, until resolved.

---

# Content Hub, Instructor Pages & Tenant Public Site UX Blueprint

Trace ID: TRC-UI-CONTENT-HUB-001
Related: TRC-PUBLIC-BOOKING-001, TRC-CONTENT-HUB-001, TRC-UI-PUBLIC-PAGE-001, TRC-UI-SYSTEM-001
Depends on: content-hub-blueprint.md, archetypes.md, practitioner-public-page-spec.md, branding.md
Issue: #443

---

## Purpose

Define the UX for three coordinated surfaces:

- **Content authoring (admin)** — the studio editor for content pages (about, pricing,
  FAQ, custom pages), backing the `/admin/content` shell shipped in #580.
- **Instructor presentation (admin + public)** — how a studio presents its instructors
  on its public site, and the public instructor listing/profile experience.
- **Tenant public site** — the public-facing, tenant-branded rendering of published
  content pages, navigation, and SEO.

This blueprint defines *what each surface does and which states it has*. It does
**not** define the visual system (`archetypes.md`), the domain
(`content-hub-blueprint.md`), branding tokens (`branding.md`), or the public
booking/storefront flow (#335, `/book`). Where those overlap, this doc links rather
than restates.

Scope boundary: this is a documentation-first blueprint. It produces no
implementation code and no Figma file. Producing the Figma screens for each surface
is a derivable [follow-up task](#follow-up-implementation-tasks), not part of this
change — consistent with the prior UX blueprints (#320, #322, #589).

---

## Domain grounding (do not invent entities)

From `docs/architecture/domain/content-hub-blueprint.md` (Trace `TRC-CONTENT-HUB-001`):

- The owning aggregate is **`ContentPage`** (`ITenantOwned`): `Slug`, `Title`,
  `Body` (Markdown), optional `Seo`, `Status` (Draft / Published / Archived). The
  application layer never sets status directly — the aggregate decides.
- **`Slug`** is URL-safe lowercase `[a-z0-9-]`, **unique per tenant**. Two tenants may
  both own `about`.
- **`SeoMetadata`** is an optional VO: `MetaTitle`, `MetaDescription`, `OgImageUrl` —
  the author supplies only what they set.
- Editing model is **edit-the-live aggregate** — there is no draft-of-published
  branch (decision #3). Editing a Published page changes what the public sees on save.
- Admin reads use `GetTenantContentPagesQuery` (list) and `GetContentPageQuery`
  (editor load). Public reads use `GetPublishedPageBySlugQuery` — **Published only**,
  returns `PublicContentPageDto` (null → 404), and **never accepts a raw `TenantId`
  from a public client**; Website resolves tenant by host/slug upstream.
- Error codes the editor must surface: `content.slug_invalid`, `content.slug_taken`,
  `content.title_required`, `content.body_required`,
  `content.invalid_status_transition`, `content.page_not_found`.
- Integration events: `ContentPagePublished` / `ContentPageUnpublished` drive
  Website render + cache invalidation. The UI does not consume these directly.

**Instructor profiles** reuse the existing platform-scoped, portable
**`PractitionerPublicPage`** (`/p/{slug}`, see `practitioner-public-page-spec.md`).
This blueprint does **not** introduce a new tenant-scoped instructor aggregate. The
tenant instructor surface is a **read/compose surface** over existing projections:
the tenant lists the instructors it actively collaborates with
(`StudioCollaboration`, Active) and links out to each instructor's portable profile.
Tenant-side editing is limited to **presentation choices** (which instructors to
feature and their order on the public site), not to the instructor's portable
identity, bio, or trust signal.

There are **no new aggregates** in this blueprint.

---

## Surfaces covered

| Surface | Route | Archetype | Audience |
|---|---|---|---|
| Content page list | `/admin/content` | Admin (§4.3) | Studio staff |
| Content page editor | `/admin/content/new`, `/admin/content/{id}` | Admin (§4.3) | Studio staff |
| Instructor presentation | `/admin/content/instructors` | Admin (§4.3) | Studio staff |
| Public content page | `<public-namespace>/{slug}` (routing pending — see below) | Tenant-Mobile (§4.1) → Tenant-Desktop (§4.2) | Public |
| Public instructor listing | `<public-namespace>/instructors` | Tenant-Mobile (§4.1) | Public |
| Public instructor profile | `/p/{slug}` (existing) | Tenant-Mobile (§4.1) | Public |

Public surfaces use **custom, tenant-branded** components (README blueprint rule),
not Radzen. Admin surfaces use FlowOS-wrapped Radzen where appropriate.

---

## Admin — Content page list (`/admin/content`)

Backs the shell from #580; its backing query (`GetTenantContentPagesQuery`) is the
flagged dependency.

- **Purpose:** list the tenant's content pages with lifecycle status; entry point to
  create/edit.
- **Primary actions:** New page; open page for editing; filter by status; quick
  publish/unpublish/archive (each via confirmation for state changes).
- **Columns:** Title, Slug, Status badge (Draft / Published / Archived), Published at,
  Updated at.
- **Filters:** status filter (All / Draft / Published / Archived); paginated
  (`PagedResult<ContentPageListItemDto>`).

| State | Trigger | Behaviour |
|---|---|---|
| Loading | Initial fetch | Table skeleton (loading-and-progress-spec.md), reduced-motion respected. |
| Ready | Pages exist | Paginated table, status badges by text + colour. |
| Empty | No pages for tenant | Empty state with "Create your first page" CTA. |
| Error | Query fails | Inline error with retry; no partial/false data. |

Status uses **text + colour**, never colour alone (archetypes.md §3.2).

---

## Admin — Content page editor (`/admin/content/new`, `/admin/content/{id}`)

The editor for one `ContentPage`. The blueprint defines the commands
(`CreateContentPage`, `UpdateContentPage`, `ChangeContentPageSlug`,
`PublishContentPage`, `UnpublishContentPage`, `ArchiveContentPage`); this defines
the editing experience.

Form regions:

| Region | Field(s) | Notes |
|---|---|---|
| Title | `Title` | Required to publish (`content.title_required`). |
| Slug | `Slug` | URL-safe; per-tenant uniqueness checked server-side; change re-checks (`content.slug_invalid` / `content.slug_taken`). |
| Body | `Body` (Markdown) | Markdown editor with preview; required to publish (`content.body_required`). |
| SEO | `MetaTitle`, `MetaDescription`, `OgImageUrl` | All optional; see [SEO editing](#seo-metadata-editing). |
| Lifecycle | Publish / Unpublish / Archive | Maps to status transitions; each is a state-changing action → confirmation. |

Editing rules:

- **Edit-live warning:** when editing a Published page, the editor shows a persistent,
  non-blocking notice that saving updates the live public page immediately (decision
  #3 — no draft-of-published). This is the only safeguard; there is no preview-vs-live
  mechanism in MVP.
- **Slug change** is a deliberate action with its own confirmation, because it changes
  the public URL and can break inbound links.
- **State-changing actions require confirmation** (Publish, Unpublish, Archive, Slug
  change). The confirmation names the page and the consequence (e.g. "This page will
  become publicly visible").
- Invalid transitions surface `content.invalid_status_transition` as a user-safe
  message; the UI never forces a status the aggregate rejects.

| State | Trigger | Behaviour |
|---|---|---|
| Loading | Editor load (`GetContentPageQuery`) | Form skeleton. |
| Ready (Draft) | New or Draft page | All actions enabled; Publish offered. |
| Ready (Published) | Editing live page | Edit-live notice shown; Unpublish/Archive offered. |
| Validation error | Empty title/body on publish, bad slug | Inline field error mapped from `content.*` codes; submit blocked. |
| Save success | Command succeeds | Success confirmation; reflect new status/slug. |
| Not found | `content.page_not_found` | Return to list with a not-found notice; do not render a stale form. |
| Error | Command fails | Retryable error message; no optimistic state change persisted. |

---

## Admin — Instructor presentation (`/admin/content/instructors`)

Tenant-side management of **how instructors appear on the public site**, within the
boundary established in [Domain grounding](#domain-grounding-do-not-invent-entities).

- **Purpose:** choose which collaborating instructors are featured on the public site
  and in what order; nothing here edits the instructor's portable identity.
- **Source:** the tenant's Active `StudioCollaboration` set (read via query contract).
- **Primary actions:** toggle "show on public site" per instructor; set display order;
  open the instructor's portable profile (`/p/{slug}`) read-only for reference.
- **Boundary callout in UI:** the page states that bio, photo, specialties, and trust
  signal are owned by the instructor and edited on their own profile
  (`/practitioner/profile`), not here. This prevents the contradiction of two editors
  for one identity.

| State | Trigger | Behaviour |
|---|---|---|
| Loading | Fetch collaborations | List skeleton. |
| Ready | Active collaborations exist | Toggle + reorder list; each row links to `/p/{slug}`. |
| Empty | No active collaborations | Empty state explaining instructors appear after a collaboration is active. |
| Error | Query fails | Inline error with retry. |

Open question — whether per-tenant feature/order selection needs a small persisted
projection or is derived — is recorded in [Open questions](#open-questions); it does
not block the public read surface, which can default to all Active collaborations.

---

## Public — tenant site navigation & information architecture

The public site renders **published** content only, with **tenant branding**, with the
tenant resolved **server-side** by host/slug (never a client-supplied `TenantId`).

Recommended public navigation (subset, driven by which pages are Published and which
features are enabled):

- Home / about
- Classes (→ #335 storefront)
- Instructors (→ [instructor listing](#public--instructor-listing--profile))
- Prices, FAQ, custom pages (Content Hub pages)
- Contact

Navigation visibility is **not** authorization and is **not** the source of truth: a
page absent from the menu is still gated server-side, and an unpublished page does not
resolve. Public routes read tenant **public** read models only (README rule).

### Public routing — DECISION PENDING (do not implement yet)

The public URL namespace is an **unresolved Website/Public-Experience decision**
(content-hub-blueprint.md decision #4). This blueprint must not invent it. Candidate
models on the table:

| Candidate | Example | Note |
|---|---|---|
| Reserved page namespace | `/pages/{slug}` | Blueprint proposal; avoids collision with `/admin`, `/me`, `/p/{slug}`, `/book`, `/classes`. |
| Flat public routes | `/about`, `/prices`, `/faq` | Matches `information-architecture.md` Public Website group; risks slug/route collision. |
| Tenant-prefixed | `/{tenantSlug}/about` | Framing in #443 and shared with #335 storefront. |

Coordination requirement: the public content page route, the storefront (#335), and
the instructor listing must share **one** namespace decision and one slug-resolution
path. Until that decision lands, this blueprint uses `<public-namespace>/{slug}` as a
placeholder and the public render query (`GetPublishedPageBySlugQuery`) is not wired.

---

## Public — content page rendering (`<public-namespace>/{slug}`)

Renders a single `PublicContentPageDto` (`Slug, Title, Body, Seo, PublishedAt`).

- **Archetype:** Tenant-Mobile (§4.1) first, Tenant-Desktop (§4.2) enhancement; both
  themes.
- **Regions:** page title (serif H1), rendered Markdown body, tenant branding chrome
  (header/footer), SEO/OG metadata in document head.
- **Markdown rendering** is sanitised; no raw HTML execution from author content
  (`ContentFormat.Html` is reserved, not enabled in MVP).

| State | Trigger | Behaviour |
|---|---|---|
| Loading | Initial fetch | Shell + body skeleton; reduced-motion respected. |
| Ready | Published page resolves | Full render with branding + SEO head tags. |
| Not found | Slug unknown, Draft, or Archived (null DTO) | Shared 404 surface (`/error/404`). Do not confirm existence of a non-published page. |
| Error | Render/read fails | Branded error surface; never leak tenant/internal detail. |

The not-found rule mirrors `practitioner-public-page-spec.md`: a non-Published page is
not publicly discoverable and the page must not confirm it exists.

---

## Public — instructor listing & profile

- **Listing (`<public-namespace>/instructors`):** a tenant-branded grid of
  **InstructorCard** items for the studio's featured/Active collaborating instructors
  (name, avatar, discipline chips, tier-trust badge). Each card links to the
  instructor's portable profile.
- **Profile:** the existing **`/p/{slug}`** page (`practitioner-public-page-spec.md`).
  This blueprint does **not** redefine it. The instructor profile shows the aggregated
  trust signal only (tier badge + total Довіра) — never raw ledger entries
  (`trust-economy.md` §7).

| State | Trigger | Behaviour |
|---|---|---|
| Loading | Fetch featured instructors | Card-grid skeleton. |
| Ready | Featured instructors exist | InstructorCard grid; cards link to `/p/{slug}`. |
| Empty | None featured / no active collaborations | Empty state ("No instructors listed yet"). |
| Error | Query fails | Inline error; no partial data. |

New component introduced: **InstructorCard** — register in `component-catalog.md` when
built (reuses the `tier-trust` badge and discipline-tag chip from
`practitioner-public-page-spec.md`).

---

## URL structure & slug management

- Slugs are URL-safe lowercase `[a-z0-9-]`, **unique per tenant**; validated
  server-side on create and on change (`content.slug_invalid`, `content.slug_taken`).
- The slug is the public addressing key. Changing it changes the public URL — the
  editor treats slug change as a confirmed, deliberate action and warns about inbound
  link breakage. (Redirect-on-rename is **out of scope** for MVP; recorded as a
  follow-up.)
- The public **namespace** that slugs live under is the pending Website decision above;
  slug *semantics* (per-tenant uniqueness, character rules) are settled by the backend
  blueprint and are not affected by the namespace decision.

---

## SEO metadata editing

Editing experience for the optional `SeoMetadata` VO:

- **Fields:** `MetaTitle`, `MetaDescription`, `OgImageUrl` — all optional, shown in a
  collapsible "SEO" section of the editor.
- **Fallback behaviour (documented, author-visible):** when `MetaTitle` is empty the
  public page falls back to `Title`; when `MetaDescription` is empty no description tag
  is emitted; when `OgImageUrl` is empty the tenant default/branding image is used.
- **Search/share preview:** the editor shows a simple read-only preview of how the
  title/description/OG image will appear, using the fallbacks above.
- SEO fields render into the public document head only for **Published** pages.

Full SEO/GEO tooling (structured data, sitemaps) is **out of scope** (blueprint
decision #2) and is a follow-up.

---

## Tenant branding placement

Public surfaces are tenant-branded using **`TenantBranding`** tokens (`branding.md`,
coordinate with #327): logo variants, primary colour, accent, favicon.

- Branding applies to the public header/footer chrome, link/CTA accent, and the
  default OG image fallback — **not** to the authored page body, which is the studio's
  Markdown content.
- Branding **never** overrides semantic feedback states (success/warning/error/info)
  or the washi indicator language (archetypes.md §3.2) — those stay constant for
  accessibility.
- Brand colours must pass **WCAG AA** contrast before activation (`branding.md`); the
  public render trusts already-validated tokens and does not re-pick colours.
- Platform brand vs tenant brand layering follows `branding.md` (the public tenant site
  carries the tenant brand, not the FlowOS platform brand).

---

## Accessibility / responsive

- Mobile-first single column (Tenant-Mobile §4.1); desktop enhancement (§4.2). Touch
  targets ≥ 44px.
- One `<h1>` per public page (page title); headings nest logically; rendered Markdown
  preserves heading order.
- Status badges and availability convey state by **text + colour**, never colour alone.
- Images (instructor avatars, OG/brand images) lazy-load with explicit dimensions and
  meaningful `alt`; decorative motifs `alt=""`.
- `prefers-reduced-motion`: no entrance animation; grain static.
- Public content pages are indexable — emit page title and Open Graph tags from
  `SeoMetadata` with the documented fallbacks.

---

## Open questions

1. **Public routing namespace (blocking public render).** Decision #4 in
   content-hub-blueprint.md is unresolved and Website-owned. The public content route,
   #335 storefront, and instructor listing must share one namespace + slug-resolution
   decision before the public read query is wired. Does **not** block the admin slices.
2. **Instructor feature/order persistence.** Whether per-tenant "feature on public
   site" + ordering needs a small persisted selection or is derived from Active
   `StudioCollaboration`. Public listing can default to all Active collaborations until
   resolved.
3. **Slug-change redirects.** MVP has no redirect-on-rename; decide whether inbound
   link preservation is needed before public launch.

---

## Follow-up implementation tasks

- Produce the **Figma screens** for each surface (admin list, admin editor, instructor
  presentation, public content page, public instructor listing) in the shared public
  Figma file alongside #335 for visual consistency.
- Build `GetTenantContentPagesQuery` + `IContentAdminClient` to give `/admin/content`
  real data (the first, highest-value slice per the backend blueprint).
- Build the content page editor (title/slug/body/SEO + lifecycle actions) with the
  edit-live notice and `content.*` error mapping.
- Build the Markdown body editor + sanitised preview component; register in
  `component-catalog.md`.
- Build the instructor presentation admin surface over Active `StudioCollaboration`.
- Build the public content page renderer + `GetPublishedPageBySlugQuery` **after**
  routing decision #4.
- Build the public instructor listing with the new **InstructorCard** component;
  register it in `component-catalog.md`.
- Wire tenant branding tokens (#327) into public chrome and the OG-image fallback.
- Decide and record slug-change redirect behaviour before public launch.

---

## References

- `docs/architecture/domain/content-hub-blueprint.md` — ContentPage aggregate, slug
  rules, lifecycle, queries, events, routing decision #4
- `docs/ui/pages/p/[slug]/spec.md` — the portable `/p/{slug}` instructor
  profile this blueprint reuses
- `docs/ui/archetypes.md` — washi build system, archetypes (§4.1/§4.2), components,
  indicators (§3.2)
- `docs/ui/design-policy.md` — product language, Radzen-admin vs custom-public rule
- `docs/ui/component-catalog.md` — where InstructorCard + Markdown editor register
- `docs/product/branding.md` — TenantBranding model, platform vs tenant layering, WCAG
- `docs/product/information-architecture.md` — public website route group (candidate)
- `docs/ui/_archive/ui-page-map-and-plan.md` — page map placement for these surfaces
- `docs/product/trust-economy.md` — §7 privacy, tier/Довіра signal rules
- `docs/ui/contracts/loading-and-progress-spec.md` — loading/skeleton + transient motion
