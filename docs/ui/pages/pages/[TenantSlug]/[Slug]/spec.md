# Tenant public content page (`/pages/{TenantSlug}/{Slug}`) — page spec

> **D36 (DEC-314, owner 2026-10-13):** a mandatory closing action, «оновлено» and «хв читання» computed.

| field | value |
|---|---|
| **Route** | `/pages/{TenantSlug}/{Slug}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/PublicContentPage.razor` |
| **Layout** | EmbedLayout — the board draws no site header and no footer (#9322) |
| **Auth** | anon |
| **Archetype** | Public-Marketing (block-editor render) |
| **Board** | `canvas/ContentPage.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 (Content Hub) |
| **Status** | implemented (#2227) — full state contract + tenant-name branding (routing resolved, DEC-049/ADR-0013) |

> **#9322 — one article for both routes.** The article (back link «‹ <space name>» and Share, eyebrow «Сторінка простору», serif title, «оновлено <d MMMM> · N хв читання», the blocks, the closing key) is the shared component `ContentPageView`, drawn once on the `ContentPage` board; this route keeps its lookup, head tags, skeleton, error and not-found. Where the sections below describe the old header (the labelled «Опубліковано» date, the eyebrow position), the board's header above wins; see the practitioner page spec, *Header and closing key*, for the closing-key rule.

## Purpose

The **studio/tenant-scoped** counterpart to [`../../../p/[ActorSlug]/pages/[PageSlug]/spec.md`](../../../p/[ActorSlug]/pages/[PageSlug]/spec.md) — a published Content Hub page authored by a *studio/host* (tenant), addressed by `TenantSlug` + page `Slug`, rather than by an individual practitioner's actor slug. Same block-editor content model, same page-canon §6/§8a grounding.

## Domain grounding

- Backing query: `IPublicContentClient.GetPublishedPageBySlugAsync(TenantSlug, Slug)` — single-step lookup (no separate actor-resolution hop, unlike the practitioner-scoped sibling route).
- Same block vocabulary (Heading · RichText via `ContentMarkdown.ToSafeHtml` · Cta · Embed · Image · Gallery), same read-only rendering — authoring is out of scope. A video is shown in the player of YouTube (`youtube-nocookie.com`) or Vimeo, and a new one is taken from those two only; an address of any other site that was saved before is a link (#14085).

## Component inventory

Header (**tenant-name eyebrow, a LINK to `/s/{TenantSlug}`** → studio `Tenant.Name` surfaced through `PublicContentPageDto.TenantName`, composed in `PublicContentClient`; + title + optional published date, **labelled** — `<time>` with machine-readable `datetime`, rendered as `Опубліковано <date>`) + linear block stack. No `AuthDock`. Logo/brand-colour chrome is deferred (Tenant carries only Name/Slug today).

### Share (#4849)

The eyebrow and a **Share** button sit in one flex row (`.pub-content-toprow`, `justify-content: space-between`) above the title — the eyebrow, when present, on the left; Share always on the right (`margin-inline-start: auto`, so it holds its position whether or not the eyebrow renders). Same copy-link pattern the practitioner profile has carried since #2450 (`ShareAsync` → `js/share.js`'s `shareOrCopy`: native `navigator.share` where the platform offers it, clipboard copy as the fallback), reusing the icon-swap-to-check + 2s "Copied" feedback the profile page already uses. Localization keys are **`ContentPage.ActionShare`/`ContentPage.ActionShareCopied`**, not the profile's `PractitionerPublic.*` pair — this is a page a studio publishes, not a person's profile, so the key prefix follows the page's own existing `ContentPage.*` vocabulary (`ContentPage.Published`, `.Draft`, `.Archived`) rather than borrowing the profile's. The shared URL is `CanonicalUrl` (`/pages/{TenantSlug}/{Slug}`, the same value `og:url`/canonical already compute); the shared title is `Page.EffectiveTitle` (the same derived title the `<title>`/`og:title` tags use, per #4845) — never the raw, possibly-blank `MetaTitle`.

Every actor is expected to promote their own Content Hub page; before this, the tenant-scoped and actor-scoped routes were the only two SEO-complete public surfaces with no way for the page's own owner to hand out a correct link by hand.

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

### The published date is labelled (#4736)

It rendered as a bare `23 серпня 2026` under the title — no label — and a visitor read it as *today*,
then reported the page as showing a stale date. The date was never wrong; the **sentence it was in was
missing**. A date with no predicate is the reader's to guess at, and on an evergreen studio page
(«Перший візит», «Ціни») the guess that costs the studio a visitor is "this information is six days old".

It carries the `ContentPage.Published` label («Опубліковано») — a key that already existed in
`PublicResource` and was wired to nothing, which is why the gap survived review: the resource read as
proof the label was rendered somewhere. The `<time datetime>` is unchanged; only the visible text gains
the predicate.

### CTA blocks are separated buttons, not bare links (#4736)

Two adjacent `Cta` blocks («Зателефонувати» + «Написати в Instagram» on «Як оплатити») rendered as
`ЗателефонуватиНаписати в Instagram` — one run-on word, in PRODUCTION.

The cause is not a missing separator character. **`.pub-content-cta` had no CSS rule at all**: Blazor
scopes a component's CSS to that component, the class was borrowed from the sibling platform route's
stylesheet, and a class whose rules live in another component's scope is an unstyled class, not an
inherited one. So the block rendered as a bare inline `<a>`, and two inline anchors emitted by a
`@foreach` carry no whitespace between them. This is the same defect class as #4663.

A CTA renders as an inline-flex button (≥48px, `--cta-fill` with `--cta-ink`, the pair of every green key; #13725) with its own
margin, so adjacent CTAs separate on one line and wrap on a narrow viewport rather than sitting in a
fixed row.

### RichText/Embed/Image blocks have their own rules (#4812)

The remaining member of the same borrowed-class family #4736 deliberately left out — `.pub-content-richtext`,
`.pub-content-embed`, `.pub-content-img-wrap`, `.pub-content-img`, `.pub-content-img-caption` — now each
have a rule in this component's own scoped stylesheet. Not yet reported by a visitor; found by the same
code-read that found the CTA gap, with the mechanism confirmed live for the CTA half.

The image is the consequential one: `.pub-content-img` is `max-width: 100%; height: auto`, so it is
bounded by the 720px `.pub-content` column rather than rendering at its native size. `.pub-content-embed`
(the iframe) is `width: 100%` with a `16 / 9` `aspect-ratio`, matching the platform sibling's own embed
sizing.

### Gallery block has its own rules (#4990)

The remaining member of the same family — `.pub-content-gallery`, `.pub-content-gallery-item`,
`.pub-content-gallery-img`, `.pub-content-gallery-caption` — was the one #4812 explicitly left out.
Same defect: no CSS rule anywhere in the repo for these classes (the platform sibling route never had
one either, so there was nothing to borrow from — the gap predates both routes). A `Gallery` block
rendered as a bare row of native-size `<img>`s.

Now a 2-column grid (3 columns from 540px), square-cropped thumbnails (`object-fit: cover`), bounded by
the same 720px `.pub-content` column as every other block type here — not the practitioner profile's
full-bleed `.pub-gallery` section, which sits outside that column. Each item's optional caption matches
`.pub-content-img-caption`'s treatment.

## Behaviour

1. Fetch by `(TenantSlug, Slug)`; `null` → not-found branch.
2. SEO fields are **derived, not raw** (#4845): `PublicContentPageDto` already carries `EffectiveTitle`/`EffectiveDescription`/`EffectiveOgImageUrl`/`EffectiveOgImageMediaRef`, computed once by `SeoMetadata.Effective` at the domain layer — this page renders them as-is, it does not re-derive. A blank `MetaTitle` falls back to `Page.Title`; a blank `MetaDescription` falls back to an excerpt of the page's first `RichText` block (markdown syntax stripped), and to `Page.Title` only when the page has no text at all; `og:image` is **never omitted** — a blank `OgImageUrl` falls back to the first `Image` block, then to the platform default share asset (`SocialImage.Resolve`). A `canonical` URL is computed and emitted (`<link rel=canonical>` + `og:url`), and `twitter:card=summary`/`twitter:title`/`twitter:description` mirror the `og:*` title/description (#3757). Same head block, same derivation, as the practitioner-scoped sibling route — see Discrepancies for the history.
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

- **#4849's "generated social image" half is NOT a rendered card.** The task named this page in
  its "no default social asset" premise, but that premise was true only until #4845/#4858 (both
  merged after #4849 was filed) wired the same `SocialImage.Resolve` fallback chain this page's
  Behaviour section already describes — a page's own image, else the static platform default. No
  code anywhere composites a page's title/identity into a rendered image; there is no rendering
  endpoint, and none was built for this task (owner call, 2026-09-02) — the existing fallback
  already turns a bare-line share into a card, which is what #4849 actually asked to stop
  happening.

- ~~SEO metadata is more complete here than on the sibling actor-scoped route~~ — **backported by #4843**, and the remaining `??`-vs-`IsNullOrWhiteSpace` asymmetry (#4865) — **closed by #4845**: this page no longer resolves SEO fallbacks itself at all. `PublicContentPageDto.From` computes the effective title/description/image once, via `SeoMetadata.Create` (which normalizes an emptied textbox to `null` at write time, in `UpdateContentPageCommand`) and `SeoMetadata.Effective`, so a cleared field can no longer be read as set — the same defect class #4843 and #4865 each closed on one route now cannot recur on either, because there is one implementation instead of two.
- Tenant branding is **name-only** today (eyebrow). Logo + brand-colour chrome needs new `Tenant` fields and a design pass — deferred to a follow-up rather than scoped into #2227.
- Heading-level remap (H1/H2→h2, H3→h3, else→h4) is a fixed rule with no doc trail explaining *why* — flag for whoever owns Content Hub block-rendering semantics to confirm intentional vs. legacy.
