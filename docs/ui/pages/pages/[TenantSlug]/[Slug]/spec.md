# Tenant public content page (`/pages/{TenantSlug}/{Slug}`) — page spec

| field | value |
|---|---|
| **Route** | `/pages/{TenantSlug}/{Slug}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/PublicContentPage.razor` |
| **Layout** | LandingLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (block-editor render) |
| **Mockup** | *(none yet)* |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 (Content Hub) |
| **Status** | implemented (#2227) — full state contract + tenant-name branding (routing resolved, DEC-049/ADR-0013) |

## Purpose

The **studio/tenant-scoped** counterpart to [`../../../p/[ActorSlug]/pages/[PageSlug]/spec.md`](../../../p/[ActorSlug]/pages/[PageSlug]/spec.md) — a published Content Hub page authored by a *studio/host* (tenant), addressed by `TenantSlug` + page `Slug`, rather than by an individual practitioner's actor slug. Same block-editor content model, same page-canon §6/§8a grounding.

## Domain grounding

- Backing query: `IPublicContentClient.GetPublishedPageBySlugAsync(TenantSlug, Slug)` — single-step lookup (no separate actor-resolution hop, unlike the practitioner-scoped sibling route).
- Same block vocabulary (Heading · RichText via `ContentMarkdown.ToSafeHtml` · Cta · Embed · Image · Gallery), same read-only rendering — authoring is out of scope.

## Component inventory

Header (**tenant-name eyebrow, a LINK to `/s/{TenantSlug}`** → studio `Tenant.Name` surfaced through `PublicContentPageDto.TenantName`, composed in `PublicContentClient`; + title + optional published date, `<time>` with machine-readable `datetime`) + linear block stack. No `AuthDock`. Logo/brand-colour chrome is deferred (Tenant carries only Name/Slug today).

### The eyebrow is a back-link (#3720)

It was plain text until #3720, which made this page a **dead end**: its only links were `/` and
`/practitioners`, so a visitor who arrived here from search could reach the whole platform and never
the studio whose page they were reading. The sibling actor-scoped route
[`../../../p/[ActorSlug]/pages/[PageSlug]/spec.md`](../../../p/[ActorSlug]/pages/[PageSlug]/spec.md) has
carried a *back-to-author link* in the same header slot since it was built; the asymmetry was written
down but not intended — the two hosted-content routes are deliberately the same design, and this is
the second entry (after SEO metadata, below) where one of them is simply less finished than the other.

Nothing moves: the eyebrow keeps its position, type and tone, and becomes an `<a>` with the header's
standard hover/`focus-visible` treatment and a ≥44px hit area (padding, with a matching negative top
margin so the target grows without pushing the title down). `TenantSlug` is already a route parameter,
so the link needs no new read.

It is prefixed **`← `**, matching the sibling actor-scoped route. This was not in the first draft of
this spec — *"the back-edge should not announce itself as a new control"* — and the live render showed
why that was half a rule: the eyebrow was a link that read as a label, indistinguishable from the
static text it had been the hour before. **A back-edge nobody recognises as one is not much better
than a missing edge**; the arrow, not the underline, is what this design uses to say so, which is
exactly why the sibling has carried it since it was built.

## Behaviour

1. Fetch by `(TenantSlug, Slug)`; `null` → not-found branch.
2. SEO block is notably more complete than the practitioner-scoped sibling: `MetaTitle`/`MetaDescription` **fall back** to `Page.Title`/`Page.MetaDescription ?? Page.Title`, a `canonical` URL is computed and emitted (`<link rel=canonical>` + `og:url`), `og:image` renders when `OgImageUrl` is set, and `twitter:card=summary`/`twitter:title`/`twitter:description` mirror the `og:*` title/description (#3757 — this page carried a full `og:*` set but no `twitter:*` at all, the one asymmetry within a single surface the sweep found). This is the more SEO-complete of the two public content routes (see Discrepancies on the sibling page for the asymmetry).
3. Headings collapse H1/H2 source levels to a rendered `<h2>` (page title itself is the true `<h1>`), H3 stays H3, everything else falls to H4 — a fixed remap, not a passthrough of the authored level.
4. Blocks render in the same order/type-switch as the sibling route.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | **Skeleton** matching the final header + body layout (`.pub-content-skeleton`), `aria-busy="true"` + `sr-only` "Loading…" while the fetch is in flight (#2227). |
| empty data / not found | **#3719 — a direct navigation never reaches this page for this state.** `PublicSurfaceExistenceMiddleware` resolves the same tenant-and-page check BEFORE the request reaches this page at all and, when either half is missing, answers with its own shared public-404 body + a real `404` status (was `200 OK` — the body's visible "404" text and the actual HTTP status used to disagree). What follows describes this page's OWN not-found branch, which stays only for the (pre-existing, out of scope) client-side SPA-navigation case where no new HTTP response is issued: a shared `/error/404`-style surface **inside the public shell** (`.pub-content-state`, `role="status"`): `404` code + localized "Page not found" + "Back to home" (`/`). Not a redirect to the admin `/error/404` (that carries `AccountLayout` + a dashboard CTA, wrong for an anonymous visitor). Same privacy-consistent collapsing as the sibling route (tenant-miss and page-miss both land here). |
| error | Localized branded error surface (`role="alert"`) — "Something went wrong" + "Back to home" — when the content lookup throws (#2227). |

Other rows don't apply — anonymous, read-only, no mutations.

## Discrepancies / backlog

- SEO metadata is more complete here than on the sibling actor-scoped route (canonical link, og:url, og:image fallback chain, twitter:* — #3757 widened this: the sibling route today emits only `description` + a partial `og:*`, no `twitter:*`, no canonical) — worth backporting to the sibling for parity rather than leaving one route better-optimized than the other.
- Tenant branding is **name-only** today (eyebrow). Logo + brand-colour chrome needs new `Tenant` fields and a design pass — deferred to a follow-up rather than scoped into #2227.
- Heading-level remap (H1/H2→h2, H3→h3, else→h4) is a fixed rule with no doc trail explaining *why* — flag for whoever owns Content Hub block-rendering semantics to confirm intentional vs. legacy.
