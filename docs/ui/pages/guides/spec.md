# Guides — local selections and price overviews (`/guides`, `/guides/{slug}`) — page spec

Trace ID: TRC-DISCOVERY-BASELINE-001 · TRC-SEO-001 · issue #10319 · owner SEO notes 13.11 · boards [`Guides`](../../redesign/canvas/Guides.html), [`DeskGuides`](../../redesign/canvas/DeskGuides.html) (the hub: PR #12035, D52-X56, issue #12036), [`Guide`](../../redesign/canvas/Guide.html), [`DeskGuide`](../../redesign/canvas/DeskGuide.html) (ratified, PR #10334; edited in PR #12016), [`GuideVideoStates`](../../redesign/canvas/GuideVideoStates.html) (PR #12016) · issue #12020 (how-to clip, role card).

Public, no sign-in, `ReadingLayout` (the page draws its own crumbs). A guide answers a local query («йога на Подолі»): text a person can read, ending in live cards of the nearest classes from the database.

## The source of a guide

One file per guide: `docs/guides/<slug>.md`, embedded in the web image (`FlowOS.Web.csproj`), so `/guides` shows what shipped. The slug is the file name. The parser is `Guides/GuideParser.cs`; anything it does not understand throws and the file is listed in `IGuideCatalogue.Failed` — a half-read guide would publish a wrong page without a sound.

```
---
title: …            # h1, <title>, og:title
description: …      # meta description, Article.description
kicker: Гід · Київ · Поділ   # optional line above the h1
updated: 2026-11-13 # yyyy-MM-dd; shown, Article.dateModified, sitemap lastmod
city: kyiv          # optional; a slug of the city table, shown in the /guides row («Київ · …»); an unknown slug fails the catalogue
status: draft       # draft (default) or published
---
```

Body, a small markdown subset (no raw HTML):

- `## ` and `### ` headings; paragraphs; `- ` lists; pipe tables; `**bold**`; a link written as text in square brackets followed by a FlowOS path (starting with one slash) or an `https://` address in round brackets — no other link scheme, no `//host`.
- `## … {faq}` opens the FAQ: its `###` lines are questions, the paragraphs under them the answers. **`FAQPage` markup is written only from those**, a real question with its real answer (baseline §5); a guide with no such section carries none.
- `:::classes city=kyiv group=yoga district=podil space=syntez limit=4` — the live block (keys: `city` and `group` required, `district`, `space`, `limit` 1–6, default 4).
  Which guide a district links to is read from these blocks (#13906): the guide whose first block of the district is of the direction of the page (or of most of the space's classes), then one that has any block of that direction there, then any guide of the district; the most recently updated within each step.
- `:::video <clip>`, one line, `:::` — a how-to clip of one function with its caption (#12020). The clip is one of `GuideClips.Known`, shipped as `wwwroot/media/guides/<clip>.mp4` (4:5, 720×900, H.264, no sound, `+faststart`, from the marketing video tooling's `web` format) and `<clip>.jpg` (its first frame, the poster); any other name fails the parse.
- `:::cta learners|teachers|spaces`, two lines (heading, sentence), `:::` — the role card at the end, at most one per guide. `spaces` (#12023) is a guide for space owners: the teachers' card, its key leading to the space sign-up.

**A guide is published by changing `status` to `published`, by the owner, after the facts in it (prices, metro, shelter, what a space has) are checked.** A draft is read and kept but has no page, no sitemap entry and no place in the list.

## What the page does

- `/guides/{slug}`: breadcrumbs «Головна › Гіди › …» (and `BreadcrumbList`), kicker, h1, «Оновлено …», the blocks. `Article` markup (author FlowOS, an `Organization`), `FAQPage` when the FAQ exists. Canonical and share card from `PublicPageMeta`.
- The table is a table from 48rem; on the phone each row stacks under its first cell, the header words in front of the values (`data-label`).
- **The block «Найближчі заняття»** (`GuideClasses`): the next `limit` classes of the catalogue page (`IClassCatalogueClient.GetPageAsync`), filtered to the space when `space=` is given; a row is time, title, teacher and free seats, price, and links to book it (`/s/{slug}/book/{id}`); the last line goes to the space's classes or to the catalogue page. **Drawn only while the catalogue exists and there is a class; otherwise nothing, not an empty heading.**
- **The how-to clip** (`GuideVideo`, `js/guide-video.js`): `<video muted loop playsinline preload="none" poster>` in a 4:5 frame on the phone and a 16:9 frame from 48rem (the clip contained in it), the caption under it and as its `aria-label`, no controls. Nothing of the file loads before half of the frame is on screen; then it plays, and it pauses off screen. Under «less motion» the poster stays with a play key and the clip plays only after a tap. The script sets the `muted` property itself (Blazor's interactive render sets only the attribute, and Chrome then refuses to start it). `media-src 'self'` in the app's CSP lets it load. Events: `video_start` the first time it plays and `video_complete` the first time it reaches its end, once each per page, with `guide` (slug) and `clip`.
- **The role card** (board GuideVideoStates): kicker «Викладачам і просторам», the guide's heading and sentence, one key: a learners' guide «Додати простір» → `/account/sign-in?intent=host`, a guide for teachers and spaces «Почати безкоштовно» → `/account/sign-in?intent=teach`, a guide for space owners the same key → `/account/sign-in?intent=host`. The key is counted as `cta_click` with `guide` and `cta` (`add_space` / `start_free`).
- `/guides` (#12036, D52-X56): h1, one fact sentence with the count of **published** guides (D52-V1), then two shelves, each an `h2`, its guides newest first, and one key at its end:
  - «Учням» — the guides whose role card is `learners`, and a guide with no card. Key «Знайти заняття» → `/practitioners?intent=learn` (D34-W1).
  - «Викладачам і просторам» — the guides with a `teachers` or `spaces` card. Key «Почати безкоштовно» → `/account/sign-in?intent=teach`, where the same key on the home page leads (`/activate` is only in the rental guide).
  - A row's line under the description: on the mixed shelf the role word first («Просторам» / «Викладачам»; the learners' shelf heading already says who it is for), then the city when the guide has `city:`, then «оновлено …».
  - **A shelf with no published guide is not drawn at all**, its key with it, and nothing says «незабаром».
  - Each key is counted as `cta_click` with `guide=guides` and `cta` (`find_class` / `start_free`).
- A draft or an unknown slug is a **404 written by `PublicSurfaceExistenceMiddleware`** ahead of Blazor, and `/guides` is a 404 while nothing is published. The sitemap lists `/guides` and each published guide (`lastmod` = `updated`) only then.

## Not on the boards yet

- The «Поділитися» key of the board header: not drawn (no share target for a platform page yet).
- The space card (initial, address line) and the photo of the hall of the board `Guide`: a guide names the space in text and a link; a content page has no image field (немає даних).
