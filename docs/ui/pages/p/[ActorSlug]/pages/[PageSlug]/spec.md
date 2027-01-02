# Content Hub hosted sub-page (`/p/{ActorSlug}/pages/{PageSlug}`) — page spec

> **D36 (DEC-314, owner 2026-10-13):** a mandatory closing action, «оновлено» and «хв читання» computed.

| field | value |
|---|---|
| **Route** | `/p/{ActorSlug}/pages/{PageSlug}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/PlatformContentPublicPage.razor` |
| **Layout** | EmbedLayout — the board draws no site header and no footer (#9313); the page carries its own `<main>` |
| **Auth** | anon |
| **Archetype** | Public-Marketing (block-editor render, not the practitioner-profile hero) |
| **Board** | `canvas/ContentPage.html` — via [`board-index.md`](../../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 (Content Hub) |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

A **published Content Hub page authored by a practitioner** (page-canon §6 "Content Hub: hosted pages" / §8a "Content Hub management"). Distinct from [`../../../[slug]/spec.md`](../../../[slug]/spec.md) (the practitioner's *profile* hero page at `/p/{slug}`) — this route renders one arbitrary content page the practitioner published *under* their slug (e.g. an "about my teaching" or "policies" page), addressed by its own `PageSlug`.

## Domain grounding (do not invent entities)

- Backing query: `IPublicPlatformContentClient.GetPublishedPageAsync(PlatformActorId, PageSlug)`, resolved via `IPractitionerClient.GetPublicProfileBySlugAsync(ActorSlug)` first (two-step: slug → actor → page).
- Content is **block-based** (page-canon §8a "block editor": Heading · RichText · Cta · Embed · Image · Gallery), rendered read-only here — authoring lives in the Content Hub management surface, out of scope for this public route. A video is shown in the player of YouTube (`youtube-nocookie.com`) or Vimeo, and a new one is taken from those two only; an address of any other site that was saved before is a link (#14085).
- `RichText` blocks render through `ContentMarkdown.ToSafeHtml` — sanitized HTML, not raw markup (see recent PR #1866/#1871 "render RichText Markdown to sanitized HTML" — this page already reflects that).

## Component inventory

No canon feed/card vocabulary here — this is a straight content-block renderer: header (back-to-author link + title) + a linear stack of typed blocks. No `AuthDock` (nothing to submit; pure read).

**Back-link label (#3780).** page-canon §6's edge table names the label explicitly: the author's
**display name** (`PublicPractitionerProfileDto.DisplayName`, already fetched in step 1 below to
resolve the actor — no extra query), never the `ActorSlug` route parameter. The slug is the link's
`href`, not its text — the same rule the sibling tenant page already followed for its
tenant-name eyebrow (`/pages/{tenant}/{page}` → `/s/{tenant}`).

**Share (#4849).** Same row-and-behaviour pair as the sibling tenant route: the back-link and a
**Share** button share one flex row (`.pub-content-toprow`), Share pinned right
(`margin-inline-start: auto`) so it holds its position whether or not the back-link renders (it
does not when `_authorSlug` is null). `ShareAsync` calls the same `js/share.js` `shareOrCopy` the
practitioner profile (#2450) and the tenant sibling route use — native share, clipboard fallback,
icon-swap-to-check + 2s "Copied". Localization keys **`ContentPage.ActionShare`/`.ActionShareCopied`**
(shared with the tenant sibling — this route and that one are, per this spec's own Purpose section,
"deliberately the same design"). Shares `CanonicalUrl` and `_page.EffectiveTitle` — the same derived
values the `<title>`/`og:title`/canonical tags already use (#4845), never the raw author input.

## Header and closing key (#9313, shared component `ContentPageView` since #9322, board `ContentPage`, owner: one board for the space page and the teacher page)

Top row: «‹ <author display name>» back to `/p/{ActorSlug}` and Share. Then the eyebrow «Сторінка викладача», the title in the serif (`--display`, 34 px), and «оновлено <d MMMM> · N хв читання» (`PublicContentPageDto.UpdatedAt`; minutes = words of Heading + RichText blocks at 200 a minute, at least 1 — `ContentReadingTime`). When the **last** block of the page is a `Cta` it is lifted out of the text and pinned as the closing key at the foot of the screen; a page that does not end in a Cta **cannot be published** (#7576, DEC-314, D36-K-C1): `ContentPage.Publish` and `PlatformContentPage.Publish` refuse with `content.closing_action_required` unless the last block, by order, is a `Cta`. Pages published before the rule keep their state and simply show no key; the rule is checked at publish, not when a published page is edited.

## Behaviour

1. **Resolve author** by `ActorSlug` → if no profile, or the practitioner's public page doesn't resolve, fall to the not-found branch (see States) — this route does **not** independently reject a suspended/draft actor; it relies on `GetPublicProfileBySlugAsync` returning null for a non-discoverable actor (same privacy boundary as `/p/{slug}` itself — trust-economy.md §7).
2. **Resolve page** by `PageSlug` scoped to that actor's `PlatformActorId`.
3. Render blocks in `Order`; each block type maps to a fixed fragment (heading level 1–6 via `block.HeadingLevel`, rich text, CTA link, iframe embed, single image, or an image gallery grid).
4. **SEO (#4843, derivation shared with the sibling tenant route since #4845) — the head block is unconditional.** SEO fields are **derived, not raw**: `PublicContentPageDto` already carries `EffectiveTitle`/`EffectiveDescription`/`EffectiveOgImageUrl`/`EffectiveOgImageMediaRef`, computed once by `SeoMetadata.Effective` at the domain layer — this page renders them as-is. A blank `MetaTitle` falls back to `Title`; a blank `MetaDescription` falls back to an excerpt of the page's first `RichText` block (markdown syntax stripped), and to `Title` only when the page has no text at all. Both feed `<title>`, `og:title`/`og:description` and `twitter:title`/`twitter:description`; `og:url` + `<link rel=canonical>` are computed from `BaseUri` + this route; `og:image` is **never omitted** — a blank `OgImageUrl` falls back to the first `Image` block, then to the platform default share asset (`SocialImage.Resolve`); `twitter:card=summary` is always present.

   **Non-empty, not non-null, and that distinction was the bug's second half.** An emptied SEO textbox is stored as `""`, not `null` at the textbox — `UpdatePlatformContentPageCommand` now normalizes via `SeoMetadata.Create` before the field ever reaches `SeoMetadata`, so a cleared field is `null`, not `""`, by the time anything derives from it. Reading absence this way is what [`SeoPreviewCard`](../../../../../components/SeoPreviewCard/spec.md) already promised the host in the editor — the two can no longer disagree, because they call the same method.

   **The `— FlowOS` suffix the `<title>` used to carry is gone.** It appended platform branding to a title the host typed themselves, the preview card never showed it, and the tenant sibling never had one — three reasons pointing the same way, so the title is the effective title and nothing else.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | `_loading` flag → "Loading…" text inside `.pub-shell` (no skeleton — plain text, not a layout-matching skeleton per the canon "zero layout shift" rule, see Discrepancies). |
| empty data / not found | Author not found OR page not found/unpublished → identical "This page could not be found." + link home. Does **not** distinguish "no such author" from "author exists, no such page" from "page exists but unpublished" — all collapse to one generic not-found message (privacy-consistent with the `/p/{slug}` boundary, but see Discrepancies for the UX cost). **#3719** — this page's own not-found body used to render correctly under `200 OK`; `PublicSurfaceExistenceMiddleware` (`src/Web/FlowOS.Web/Middleware/`) now resolves the same author-then-page check BEFORE the request reaches this page and answers with the shared public-404 body + a real `404` status when either half is missing (a fifth route branch added on review, after the first four-route version shipped a live gap here — see that middleware's own comment). |
| unauthorized / forbidden | N/A — fully anonymous, no policy gate. |

Other rows (background refresh, partial failure, validation, mutation-*) don't apply — this is a read-only anonymous render.

## Discrepancies / backlog

- **#4849's "generated social image" half is NOT a rendered card here either** — same call as the
  tenant sibling route, and for the same reason: `SocialImage.Resolve`'s fallback chain (own image
  → static platform default) already closed the "og:image never omitted" gap #4849 named, via
  #4843/#4845, both merged after #4849 was filed. No per-page title/identity image generation was
  built (owner call, 2026-09-02).

- Loading state is plain text ("Loading…"), not a skeleton reserving the final layout's dimensions — page-canon §8's "initial loading" row calls for "zero layout shift while data is in flight"; this page will shift once content resolves.
- The not-found branch is a single generic message for three distinct causes (no author / no page / unpublished page) — correct for privacy (never confirm a specific cause), but worth a design pass on whether *some* differentiation is safe to add without leaking existence (e.g. distinguishing "bad slug entirely" from "content not public yet" is arguably safe if the author's own root profile at `/p/{ActorSlug}` still resolves).
- ~~OG tags only render when the author set `MetaTitle`/`MetaDescription`; no canonical link~~ — **closed by #4843**, which brought this route to full parity with the tenant sibling (fallbacks, `og:image`, `og:url`, `twitter:*`, canonical). The asymmetry had been written down in three specs at once — here, on the sibling route, and on `SeoPreviewCard` — and stayed open for as long as each of them was a note about somebody else's file.
