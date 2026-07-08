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

The **studio/tenant-scoped** counterpart to [`../../p/[ActorSlug]/pages/[PageSlug]/spec.md`](../../p/[ActorSlug]/pages/[PageSlug]/spec.md) — a published Content Hub page authored by a *studio/host* (tenant), addressed by `TenantSlug` + page `Slug`, rather than by an individual practitioner's actor slug. Same block-editor content model, same page-canon §6/§8a grounding.

## Domain grounding

- Backing query: `IPublicContentClient.GetPublishedPageBySlugAsync(TenantSlug, Slug)` — single-step lookup (no separate actor-resolution hop, unlike the practitioner-scoped sibling route).
- Same block vocabulary (Heading · RichText via `ContentMarkdown.ToSafeHtml` · Cta · Embed · Image · Gallery), same read-only rendering — authoring is out of scope.

## Component inventory

Header (**tenant-name eyebrow** → studio `Tenant.Name` surfaced through `PublicContentPageDto.TenantName`, composed in `PublicContentClient`; + title + optional published date, `<time>` with machine-readable `datetime`) + linear block stack. No `AuthDock`. Logo/brand-colour chrome is deferred (Tenant carries only Name/Slug today).

## Behaviour

1. Fetch by `(TenantSlug, Slug)`; `null` → not-found branch.
2. SEO block is notably more complete than the practitioner-scoped sibling: `MetaTitle`/`MetaDescription` **fall back** to `Page.Title`/`Page.MetaDescription ?? Page.Title`, a `canonical` URL is computed and emitted (`<link rel=canonical>` + `og:url`), and `og:image` renders when `OgImageUrl` is set. This is the more SEO-complete of the two public content routes (see Discrepancies on the sibling page for the asymmetry).
3. Headings collapse H1/H2 source levels to a rendered `<h2>` (page title itself is the true `<h1>`), H3 stays H3, everything else falls to H4 — a fixed remap, not a passthrough of the authored level.
4. Blocks render in the same order/type-switch as the sibling route.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | **Skeleton** matching the final header + body layout (`.pub-content-skeleton`), `aria-busy="true"` + `sr-only` "Loading…" while the fetch is in flight (#2227). |
| empty data / not found | Shared `/error/404`-style surface **inside the public shell** (`.pub-content-state`, `role="status"`): `404` code + localized "Page not found" + "Back to home" (`/`). Not a redirect to the admin `/error/404` (that carries `AccountLayout` + a dashboard CTA, wrong for an anonymous visitor). Same privacy-consistent collapsing as the sibling route (tenant-miss and page-miss both land here). |
| error | Localized branded error surface (`role="alert"`) — "Something went wrong" + "Back to home" — when the content lookup throws (#2227). |

Other rows don't apply — anonymous, read-only, no mutations.

## Discrepancies / backlog

- SEO metadata is more complete here than on the sibling actor-scoped route (canonical link, og:url, og:image fallback chain) — worth backporting to the sibling for parity rather than leaving one route better-optimized than the other.
- Tenant branding is **name-only** today (eyebrow). Logo + brand-colour chrome needs new `Tenant` fields and a design pass — deferred to a follow-up rather than scoped into #2227.
- Heading-level remap (H1/H2→h2, H3→h3, else→h4) is a fixed rule with no doc trail explaining *why* — flag for whoever owns Content Hub block-rendering semantics to confirm intentional vs. legacy.
