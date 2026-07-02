# Find practitioners (`/admin/practitioners`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/practitioners` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/PractitionerBrowsePage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Studio-side discovery surface: browse practitioners whose disciplines match what the studio has configured as "welcomed" in Studio settings, as a pre-step to outreach/onboarding them. Not a CRM — no invite/message action exists yet, just a name link out to the practitioner's public profile.

## Component inventory

Custom (non-canon) discipline-chip filter (`pb-chip`) and result-card discipline tags (`disc-tag`) — **see Discrepancies**, neither is the canon `DisciplinePicker`. Result grid is a plain `pb-grid` of `pb-card` divs (name link + discipline tags), not a feed-barrel.

## Behaviour

- On load, resolves the caller's tenant; if none, silently redirects to `/`.
- Fetches the studio's "welcomed" disciplines from Studio settings. If none configured, shows a configure-prompt with a link to `/admin/settings/studio` instead of searching.
- Otherwise runs a practitioner search filtered by the welcomed disciplines (default: all selected) and renders a card grid; each card links to `/p/{slug}` and lists the practitioner's disciplines as coloured tags.
- Discipline chips above the grid let the admin toggle individual disciplines on/off, live-refining the search (`ToggleDisciplineAsync` re-searches on every click).
- Empty result set shows a plain message, no assist/suggested action.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | A **skeleton grid** of 6 placeholder cards (`pb-grid--skeleton`, `aria-busy`) — one of the few Admin pages that does this; most others just show "Loading…" text (see Discrepancies). |
| needs-configure | Not in the standard §8 table — a studio-specific precondition gate (no welcomed disciplines yet) with its own copy + a settings link, shown instead of the search UI. |
| empty data | Plain "no practitioners found" message — no suggested action, no link to broaden the filter. |
| ready | Chips (if any welcomed disciplines) + card grid. |

## Discrepancies / backlog

- **Card-grid, not lines/perspective**: `pb-card` renders each result as a bordered/rounded box in a grid — component-canon §0 law 3 ("Perspective & lines, not cards... never stacked rounded boxes/cards") calls for the feed-barrel or line-rows here instead.
- **Three different discipline-chip renderings on one page**: the filter chips (`pb-chip`, plain text label, toggled by a CSS class) and the result-card tags (`disc-tag--{element}`, coloured background per element) both diverge from the canon `DisciplinePicker` (component-canon §2: flat wrap, selected tones in its element colour, **never labelled**) — this page's chips *are* labelled by discipline name and the result tags carry a coloured background, not colour-as-the-only-signal. Candidate for the `Discipline*` component consolidation.
- **No Forbidden state UI**: an unresolvable tenant silently `Navigation.NavigateTo("/")`s instead of showing the `Common.AccessUnavailable` panel the CRM/memberships pages use for the same underlying condition — inconsistent handling of a missing-tenant-claim across Admin pages.
- Skeleton loading here is a **good existing precedent** other Admin list pages lack (most show plain "Loading…" text) — worth pointing at when addressing the facet-wide no-skeleton gap noted across #1872/#1876.
