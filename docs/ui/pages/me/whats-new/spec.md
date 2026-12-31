# What's new (`/me/whats-new`) — page spec

> **D23 (DEC-261, owner 2026-10-13), board ratified via PR #9418:** the tabs «Для мене / Усе», groups by the release day, role tags in capitals, a dot for unread; the entry shows «N нових».

| field | value |
|---|---|
| **Route** | `/me/whats-new` (query `?for=practitioner\|studio\|client` pre-selects the filter) |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/WhatsNew/WhatsNewPage.razor` over `WhatsNewList` of `FlowOS.Web.UI`; the app: `src/App/FlowOS.App/Components/Pages/WhatsNewPage.razor` over the same list |
| **Layout** | `MainLayout` — not a `StudentMeLayout` page: no `.me-tabs` strip, no facet chrome. Lives under `/me/` in the URL, as `/me/notifications` and `/me/feedback` do |
| **Auth** | auth (base `[Authorize]`, no policy) — every role reads it |
| **Archetype** | Personal list page — a dated, read-only list, same family as [`/me/notifications`](../notifications/spec.md) (the nearest precedent). Not a Feed cell, not a Form, not Settings |
| **Board** | `canvas/WhatsNew.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | N/A — `../notifications/mockup.html` is the nearest in-repo precedent for the list shape |
| **Status** | built (#6974) |
| **Trace ID** | `TRC-PROC-RELEASE-WINDOW-001` |

## Purpose

After each weekly release window (`docs/process/project-management/release-windows.md`) a person should be able
to learn **what changed for them**, in plain sentences, without reading an engineering feed. This page lists the
published changelog entries (`docs/process/project-management/changelog.md`), newest window first, filterable by
who the change matters to. It is the destination of the in-app release notification (#6976).

## Why a standalone page and not a Стрічка feed group

`page-canon.md` §6 keeps management **lists of domain data** in the feed. A release note is not a projection of
the signed-in person's own domain events — it is platform-authored content addressed to everyone — so there is no
feed cell to project it into, exactly the reasoning `/me/notifications` and `/me/feedback` already record. It
stays a plain page inside the shell.

## Component inventory

Canon vocabulary (`component-canon.md`): **Header** · one **Segment** filter (`FlowSegmented`, the shipped
implementation of the Segment/Tabs rows in §2) · **flat divided rows** grouped under a window heading. No cards,
no `flow-panel`, no dock, no Plate, no table.

- **Header** — «Що нового» (Cormorant 600, 24px at 390). No subtitle.
- **Tabs** — two, «Для мене» (default) | «Усе», a radiogroup of equal columns, 44px, 15px/600, the active one on a 2px
  `--take` line. «Для мене» is what is addressed to the person's roles (`ReleaseAudienceMapping`, the same mapping the
  release notification uses); «Усе» is the whole changelog. An account with no product audience (platform-only) opens on
  «Усе».
- **Day heading** — small caps 11px/700, the day the window closes («11 жовтня»), newest first. The changelog carries a
  window, not a day, so one heading per window. A window with nothing for the tab is omitted.
- **Row** — one anchor to the issue (new tab), min 60px: an 8px dot when the window closed after the person last opened
  the page (a blank 8px slot otherwise), the sentence at 16px, under it a small-caps audience tag (ХОСТ · ВИКЛАДАЧ ·
  УЧЕНЬ, «УСІ» for all three), a chevron on the right. A sentence repeated in several changelog sections is one row.
- The navigation dock stays (D52-K1); there is no action row.

## Behaviour

- **Data** — the changelog files embedded in the web image (`docs/changelog/<YYYY>-W<WW>.md`). No GitHub call at
  runtime: the page shows exactly what shipped in the running image.
- **Default tab** — «Для мене». `?for=all` opens «Усе»; `?for=practitioner|studio|client` (the release notification,
  #6976) opens «Для мене» narrowed to that one audience; an unknown value is the bare «Для мене».
- **Selection** is a query parameter, so the choice survives a reload and is shareable; it is not stored per user.
- **Pagination** — none. The newest N windows are shown (N = 12) with a «Показати давніші» row at the end if more
  exist. No infinite scroll.
- **In the app** (#13970) the list is the same and comes over `/api/me/whats-new`, so it has a skeleton while it is read and an error with a retry when it was not; the visit is marked after the read, by a call of its own.
- **A malformed week file** shows a single inline retryable message in place of that window only; it never blanks
  the page and never throws to the error boundary.

## Required states

| State | Handling |
|---|---|
| `loading` | resources are embedded, so this is near-instant; if a skeleton is shown it is three rows at final height, 150ms show-delay |
| `empty` (no releases at all) | «Поки що немає оновлень» + a muted line «Тут зʼявляться зміни після першого релізного вікна» — no call to action |
| `empty` (nothing for this audience) | «Для цієї групи нових змін немає» + «Усі» as a plain text key to widen the filter. A **different string** from the one above |
| `ready` | filter + windows + rows |
| `error` | the inline retryable message for the window that failed to parse |
| `permission-denied` | n/a — base `[Authorize]` only; an anonymous visitor is sent to sign-in by the shell |

## Accessibility & mobile (frontend-ux Step 4)

One column at every width, content max-width 560px like `/me/notifications`. The filter is a single tap target row
(≥44px); the active segment is conveyed by the `--take-ink` bold label **and** the sliding line (not colour
alone, WCAG 1.4.1). Window headings are `<h2>`, rows are a `<ul role="list">`. Body ≥16px on mobile. Both themes
via the shared tokens.

## What this page deliberately does not add

Search · reactions, comments, share, RSS · a
feedback call to action (`/me/feedback` exists) · cards · multi-select audience.

## Entry point

There is **no** permanent entry and none is wanted (owner, 2026-10-05): until #6976 lands the page is reachable
by URL; afterwards by the release notification.

## Decisions (owner, 2026-10-05) and follow-ups

1. **Authenticated only.** The page stays `/me/whats-new` behind `[Authorize]`; no public copy.
2. **A person with several roles chooses one.** The page does not guess across roles and has no multi-select:
   the filter is the role picker. The default is the active facet when the person has a single audience
   mapping, otherwise «Усі»; the person then picks, and `?for=` makes the pick shareable.
3. **No permanent launcher tile.** The page is reached through the release notification (#6976) and by URL.
4. **Sitemap row comes with the page.** `SitemapDocCoverageGuardTests` rejects a row whose route no `@page` serves, so
   the `/me/whats-new` row is added in the PR that builds the page, not in this spec-first one.
5. **Archetype indexes updated.** "Personal list page" is now listed in `docs/ui/archetypes.md` and
   `docs/ui/pages/ARCHETYPES.md`, with `/me/notifications` and this page as its instances.
