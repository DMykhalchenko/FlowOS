# Content Hub hosted sub-page (`/p/{ActorSlug}/pages/{PageSlug}`) — page spec

| field | value |
|---|---|
| **Route** | `/p/{ActorSlug}/pages/{PageSlug}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/PlatformContentPublicPage.razor` |
| **Layout** | LandingLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (block-editor render, not the practitioner-profile hero) |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 (Content Hub) |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

A **published Content Hub page authored by a practitioner** (page-canon §6 "Content Hub: hosted pages" / §8a "Content Hub management"). Distinct from [`../../../[slug]/spec.md`](../../../[slug]/spec.md) (the practitioner's *profile* hero page at `/p/{slug}`) — this route renders one arbitrary content page the practitioner published *under* their slug (e.g. an "about my teaching" or "policies" page), addressed by its own `PageSlug`.

## Domain grounding (do not invent entities)

- Backing query: `IPublicPlatformContentClient.GetPublishedPageAsync(PlatformActorId, PageSlug)`, resolved via `IPractitionerClient.GetPublicProfileBySlugAsync(ActorSlug)` first (two-step: slug → actor → page).
- Content is **block-based** (page-canon §8a "block editor": Heading · RichText · Cta · Embed · Image · Gallery), rendered read-only here — authoring lives in the Content Hub management surface, out of scope for this public route.
- `RichText` blocks render through `ContentMarkdown.ToSafeHtml` — sanitized HTML, not raw markup (see recent PR #1866/#1871 "render RichText Markdown to sanitized HTML" — this page already reflects that).

## Component inventory

No canon feed/card vocabulary here — this is a straight content-block renderer: header (back-to-author link + title) + a linear stack of typed blocks. No `AuthDock` (nothing to submit; pure read).

**Back-link label (#3780).** page-canon §6's edge table names the label explicitly: the author's
**display name** (`PublicPractitionerProfileDto.DisplayName`, already fetched in step 1 below to
resolve the actor — no extra query), never the `ActorSlug` route parameter. The slug is the link's
`href`, not its text — the same rule the sibling tenant page already followed for its
tenant-name eyebrow (`/pages/{tenant}/{page}` → `/s/{tenant}`).

## Behaviour

1. **Resolve author** by `ActorSlug` → if no profile, or the practitioner's public page doesn't resolve, fall to the not-found branch (see States) — this route does **not** independently reject a suspended/draft actor; it relies on `GetPublicProfileBySlugAsync` returning null for a non-discoverable actor (same privacy boundary as `/p/{slug}` itself — trust-economy.md §7).
2. **Resolve page** by `PageSlug` scoped to that actor's `PlatformActorId`.
3. Render blocks in `Order`; each block type maps to a fixed fragment (heading level 1–6 via `block.HeadingLevel`, rich text, CTA link, iframe embed, single image, or an image gallery grid).
4. SEO: `MetaTitle`/`MetaDescription` → `<meta name=description>`/`og:title` only when either is set on the page (no fallback to page title for OG — see Discrepancies).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | `_loading` flag → "Loading…" text inside `.pub-shell` (no skeleton — plain text, not a layout-matching skeleton per the canon "zero layout shift" rule, see Discrepancies). |
| empty data / not found | Author not found OR page not found/unpublished → identical "This page could not be found." + link home. Does **not** distinguish "no such author" from "author exists, no such page" from "page exists but unpublished" — all collapse to one generic not-found message (privacy-consistent with the `/p/{slug}` boundary, but see Discrepancies for the UX cost). **#3719** — this page's own not-found body used to render correctly under `200 OK`; `PublicSurfaceExistenceMiddleware` (`src/Web/FlowOS.Web/Middleware/`) now resolves the same author-then-page check BEFORE the request reaches this page and answers with the shared public-404 body + a real `404` status when either half is missing (a fifth route branch added on review, after the first four-route version shipped a live gap here — see that middleware's own comment). |
| unauthorized / forbidden | N/A — fully anonymous, no policy gate. |

Other rows (background refresh, partial failure, validation, mutation-*) don't apply — this is a read-only anonymous render.

## Discrepancies / backlog

- Loading state is plain text ("Loading…"), not a skeleton reserving the final layout's dimensions — page-canon §8's "initial loading" row calls for "zero layout shift while data is in flight"; this page will shift once content resolves.
- The not-found branch is a single generic message for three distinct causes (no author / no page / unpublished page) — correct for privacy (never confirm a specific cause), but worth a design pass on whether *some* differentiation is safe to add without leaking existence (e.g. distinguishing "bad slug entirely" from "content not public yet" is arguably safe if the author's own root profile at `/p/{ActorSlug}` still resolves).
- OG tags (`description`/`og:title`) only render when the page author explicitly set `MetaTitle`/`MetaDescription` — no fallback to the page's own `Title`, unlike the sibling route `/pages/{TenantSlug}/{Slug}` (see [`../../../../pages/[TenantSlug]/[Slug]/spec.md`](../../../../pages/[TenantSlug]/[Slug]/spec.md)), which does fall back. Worth reconciling so both hosted-content routes have consistent SEO defaults.
- No canonical `<link rel="canonical">`, unlike the tenant-scoped sibling route — another SEO-parity gap between the two Content Hub public routes.
