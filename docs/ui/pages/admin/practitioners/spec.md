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
| **Status** | implemented — flat line-rows + localized (#2040) |

> ⚠ **This surface is slated to FOLD into the Стрічка ring (#2473, smith 2026-07-11).** The `/admin/*` exception that licensed a dedicated management screen is retired: a management **list** is a **feed cell** (drum + `FlowCard` + item-open, next-move on the dock), and this route survives as a **redirect** — the same resolution `/practitioner/{spaces,payments,trust,calendar}` already took. Bulk operations move to a **selection-mode toggle** on the drum; volume is handled by **narrowing the window** (a date range), not by scaling a client-side filter. See page-canon §6 → *route → flow collapse*.
>
> **What that means for this spec:** it documents the surface **as it ships today** and stays accurate until the fold lands. Do not invest in it as a long-lived design (no new states, no new chrome) — and when the fold PR lands, rewrite this spec to describe the redirect + the cell, rather than annotating it.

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
| initial loading | Skeleton rows from `FlowAdminList` (`.fal-skel`, §2451) — matches a real row's dimensions, 150ms show-delay so a fast load never flashes it. |
| needs-configure | Not in the standard §8 table — a studio-specific precondition gate (no welcomed disciplines yet) with its own copy + a settings link, shown instead of the search UI. |
| empty data | Plain "no practitioners found" message — no suggested action, no link to broaden the filter. |
| ready | Chips (if any welcomed disciplines) + card grid. |

## Discrepancies / backlog

- ✅ **Card-grid → flat line-rows (resolved, #2040).** `pb-card` bordered boxes are retired; results now render as `FlowAdminList` line-rows on tone (`pb-row`: name + element-dot disciplines + chevron, whole-row link to `/p/{slug}`), satisfying component-canon §0 law 3. Result disciplines now use the `flow-el-dot` element dot + name (colour is no longer the only signal) instead of the coloured-background `disc-tag`.
- ✅ **Forbidden state (resolved, #2040).** A missing tenant claim now shows the `Common.AccessUnavailable` panel (CRM/memberships-consistent) instead of a silent `NavigateTo("/")`.
- ✅ **Localized (resolved, #2040).** All page copy moved to `AdminResource` (`Practitioners.*`, en + uk); the page was previously hard-coded English.
- **Deferred — discipline-chip consolidation.** The filter chips (`pb-chip`, labelled, class-toggled) still diverge from the canon `DisciplinePicker` (component-canon §2: flat wrap, element-colour tones, never labelled). Left as-is here; folds into the `Discipline*` component consolidation (its own task), not this §0 pass.
- ~~**No skeleton loading state (LIVE...)**~~ **RESOLVED (#2451), for real this time.** `FlowAdminList`'s `Loading` branch now renders skeleton rows (`.fal-skel`, matching a real row's `--accent`-derived dimensions, shimmer + 150ms show-delay) instead of a plain text note — fixed once at the primitive, closing this gap and [`../schedule/spec.md`](../schedule/spec.md)'s identical one together. This line previously claimed the gap was closed when it was not (canon-rot sweep #2449 caught it); this resolution is code-verified, not asserted — see `FlowAdminList.razor`/`.razor.css` and `FlowAdminListTests.RendersSkeletonRows_WhenLoading_NotAPlainTextNote`.
