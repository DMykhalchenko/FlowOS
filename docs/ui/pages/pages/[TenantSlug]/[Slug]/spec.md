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
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The **studio/tenant-scoped** counterpart to [`../../p/[ActorSlug]/pages/[PageSlug]/spec.md`](../../p/[ActorSlug]/pages/[PageSlug]/spec.md) — a published Content Hub page authored by a *studio/host* (tenant), addressed by `TenantSlug` + page `Slug`, rather than by an individual practitioner's actor slug. Same block-editor content model, same page-canon §6/§8a grounding.

## Domain grounding

- Backing query: `IPublicContentClient.GetPublishedPageBySlugAsync(TenantSlug, Slug)` — single-step lookup (no separate actor-resolution hop, unlike the practitioner-scoped sibling route).
- Same block vocabulary (Heading · RichText via `ContentMarkdown.ToSafeHtml` · Cta · Embed · Image · Gallery), same read-only rendering — authoring is out of scope.

## Component inventory

Header (title + optional published date, `<time>` with machine-readable `datetime`) + linear block stack. No `AuthDock`.

## Behaviour

1. Fetch by `(TenantSlug, Slug)`; `null` → not-found branch.
2. SEO block is notably more complete than the practitioner-scoped sibling: `MetaTitle`/`MetaDescription` **fall back** to `Page.Title`/`Page.MetaDescription ?? Page.Title`, a `canonical` URL is computed and emitted (`<link rel=canonical>` + `og:url`), and `og:image` renders when `OgImageUrl` is set. This is the more SEO-complete of the two public content routes (see Discrepancies on the sibling page for the asymmetry).
3. Headings collapse H1/H2 source levels to a rendered `<h2>` (page title itself is the true `<h1>`), H3 stays H3, everything else falls to H4 — a fixed remap, not a passthrough of the authored level.
4. Blocks render in the same order/type-switch as the sibling route.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | **None implemented** — no loading branch at all; the page renders nothing until `OnParametersSetAsync` resolves, then flips straight to not-found or content (see Discrepancies — this is a gap relative to the sibling practitioner-scoped route, which at least shows "Loading…"). |
| empty data / not found | Generic "Page not found." + link home — single message, no cause differentiation (same privacy-consistent collapsing as the sibling route). |

Other rows don't apply — anonymous, read-only, no mutations.

## Discrepancies / backlog

- **No loading state at all** — unlike [`../../p/[ActorSlug]/pages/[PageSlug]/spec.md`](../../p/[ActorSlug]/pages/[PageSlug]/spec.md), which at least shows "Loading…" text. This route has a blank render until the fetch resolves; page-canon §8 requires an "initial loading" skeleton for every page — this is a genuine gap, not a stylistic difference.
- SEO metadata is more complete here than on the sibling actor-scoped route (canonical link, og:url, og:image fallback chain) — worth backporting to the sibling for parity rather than leaving one route better-optimized than the other.
- Heading-level remap (H1/H2→h2, H3→h3, else→h4) is a fixed rule with no doc trail explaining *why* — flag for whoever owns Content Hub block-rendering semantics to confirm intentional vs. legacy.
