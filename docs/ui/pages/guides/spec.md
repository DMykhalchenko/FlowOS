# Guides — local selections and price overviews (`/guides`, `/guides/{slug}`) — page spec

Trace ID: TRC-DISCOVERY-BASELINE-001 · TRC-SEO-001 · issue #10319 · owner SEO notes 13.11 · boards [`Guides`](../../redesign/canvas/Guides.html), [`DeskGuides`](../../redesign/canvas/DeskGuides.html), [`Guide`](../../redesign/canvas/Guide.html), [`DeskGuide`](../../redesign/canvas/DeskGuide.html) (ratified, PR #10334).

Public, no sign-in, `ReadingLayout` (the page draws its own crumbs). A guide answers a local query («йога на Подолі»): text a person can read, ending in live cards of the nearest classes from the database.

## The source of a guide

One file per guide: `docs/guides/<slug>.md`, embedded in the web image (`FlowOS.Web.csproj`), so `/guides` shows what shipped. The slug is the file name. The parser is `Guides/GuideParser.cs`; anything it does not understand throws and the file is listed in `IGuideCatalogue.Failed` — a half-read guide would publish a wrong page without a sound.

```
---
title: …            # h1, <title>, og:title
description: …      # meta description, Article.description
kicker: Гід · Київ · Поділ   # optional line above the h1
updated: 2026-11-13 # yyyy-MM-dd; shown, Article.dateModified, sitemap lastmod
status: draft       # draft (default) or published
---
```

Body, a small markdown subset (no raw HTML):

- `## ` and `### ` headings; paragraphs; `- ` lists; pipe tables; `**bold**`; a link written as text in square brackets followed by a FlowOS path (starting with one slash) or an `https://` address in round brackets — no other link scheme, no `//host`.
- `## … {faq}` opens the FAQ: its `###` lines are questions, the paragraphs under them the answers. **`FAQPage` markup is written only from those**, a real question with its real answer (baseline §5); a guide with no such section carries none.
- `:::classes city=kyiv group=yoga district=podil space=syntez limit=4` — the live block (keys: `city` and `group` required, `district`, `space`, `limit` 1–6, default 4).

**A guide is published by changing `status` to `published`, by the owner, after the facts in it (prices, metro, shelter, what a space has) are checked.** A draft is read and kept but has no page, no sitemap entry and no place in the list.

## What the page does

- `/guides/{slug}`: breadcrumbs «Головна › Гіди › …» (and `BreadcrumbList`), kicker, h1, «Оновлено …», the blocks. `Article` markup (author FlowOS, an `Organization`), `FAQPage` when the FAQ exists. Canonical and share card from `PublicPageMeta`.
- The table is a table from 48rem; on the phone each row stacks under its first cell, the header words in front of the values (`data-label`).
- **The block «Найближчі заняття»** (`GuideClasses`): the next `limit` classes of the catalogue page (`IClassCatalogueClient.GetPageAsync`), filtered to the space when `space=` is given; a row is time, title, teacher and free seats, price, and links to book it (`/s/{slug}/book/{id}`); the last line goes to the space's classes or to the catalogue page. **Drawn only while the catalogue exists and there is a class; otherwise nothing, not an empty heading.**
- `/guides`: h1, one fact sentence with the count (D52-V1), the published guides newest first.
- A draft or an unknown slug is a **404 written by `PublicSurfaceExistenceMiddleware`** ahead of Blazor, and `/guides` is a 404 while nothing is published. The sitemap lists `/guides` and each published guide (`lastmod` = `updated`) only then.

## Not on the boards yet

- The «Поділитися» key of the board header: not drawn (no share target for a platform page yet).
- The space card (initial, address line) and the photo of the hall of the board `Guide`: a guide names the space in text and a link; a content page has no image field (немає даних).
