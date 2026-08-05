# Practitioner directory (`/practitioners`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioners` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/PractitionerDirectoryPage.razor` |
| **Layout** | LandingLayout |
| **Auth** | anon (`@attribute [AllowAnonymous]`) |
| **Archetype** | Tenant-Mobile (public discovery surface) — the same stance as [`../s/[Slug]/classes/spec.md`](../s/[Slug]/classes/spec.md): no `FlowDock`, no admin chrome, no Radzen |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 |
| **Canon** | page-canon §8 (required states) · §8a *Content Hub hosted page* (the discovery graph this page is the entry to) · component-canon §2 (discipline/element colour) |
| **Status** | spec-first for #3599 (epic #3598) |

## Purpose

The public **entry point** to the discovery graph. Before #3599 the homepage linked only to
sign-in / register / legal / bring-flowos, so an anonymous visitor could reach a practitioner's
`/p/{Slug}` **only by already holding the link** — the platform had a discovery API and no way in.
This page is that way in: browse the active practitioners, narrow by element and discipline, open a
profile.

**It is not `/discover`.** `/discover` is an *authenticated* route that redirects into the Стрічка
feed ring (#1986, [`../discover/spec.md`](../discover/spec.md)) — the ring is a projection of *your*
world and presupposes a session. This page is the anonymous half, and the two do not merge: a visitor
has no feed to project into. The distinguishing fact is auth, not vocabulary.

**Scope — practitioners only.** The #3599 acceptance criteria also name studios (`/s/{Slug}/classes`).
No cross-tenant studio read exists anywhere in the codebase, and adding one is not an implementation
detail: `Tenant` carries no "listed in the public directory" flag, so listing tenants would publish
every studio that exists, including one that never intended a public presence. Ruled by the owner
(2026-08-05) to ship the practitioner half against the already-sanctioned anonymous API and carry the
studio half to a follow-up **with the consent question attached**. See *Discrepancies / backlog*.

## Domain grounding (verified against code 2026-08-05)

The read is **in-process**, not an HTTP round-trip — this is server-rendered Blazor, so the page calls
a Web-layer client exactly as `/p/{Slug}` and `/s/{Slug}/classes` do:

- `IDiscoverClient.SearchPractitionersAsync(elements, disciplines, pageSize, ct)`
  (`src/Web/FlowOS.Web/Practitioner/DiscoverClient.cs:37`) → `SearchPractitionersHandler` resolved
  from a **fresh DI child scope** per operation (ADR-0014 — a public page and its children must not
  race the one circuit-scoped `DbContext`, #2453). It already existed for `/practitioner/find-space`;
  #3599 adds **no** new client method and **no** new query.
- It derives discipline names for the selected elements from `IDisciplineTaxonomyReader` and unions
  them with the explicit discipline filter, so **element and discipline are one filter downstream**,
  not two.
- Result: `PractitionerSearchResultReadModel(ProfileId, DisplayName, ProfileSlug, Disciplines)`,
  where `DisciplineSearchItemDto(Name, Element)`. No avatar, no bio, no location — the row shows what
  the read model carries and nothing more.
- **Platform-scoped, not tenant-scoped** (`PractitionerDbContext` has no `TenantId` filter —
  `PractitionerProfile` is `IPlatformOwned`), which is what makes a cross-studio directory legitimate
  at all. Only `Status == Active` profiles are returned
  (`EfPractitionerProfileRepository.SearchAsync:44`).

### What the page deliberately does NOT use

`GET /practitioners/search` and `GET /practitioners/by-discipline/{name}`
(`src/Web/FlowOS.Web/Practitioner/PractitionerDiscoveryEndpoints.cs`) exist and are `AllowAnonymous`,
and #3599's issue body names them. The page does not call them, for the same reason
`s/[Slug]/classes` does not call an endpoint: a server-rendered component calling its own host over
HTTP buys a serialization round-trip, a second auth surface and a duplicated failure mode for nothing.
They stay as they are, for an external consumer.

Two facts about them are worth recording rather than inheriting silently, because a later reader will
assume the page mirrors the endpoint:

- **The endpoint answers an empty search with `404 practitioner.no_results`**, not an empty `200`.
  That collapses "nothing matched your filter" into "this route is wrong", which a browse surface
  cannot use — the empty state below is a first-class state, not an error. Calling the handler
  directly returns the empty list the page needs.
- **`count` in the `/search` envelope is the page's own length, not a total.** There is no total-count
  read, which is why this page pages by *growing the window* rather than showing "N of M" (below).

## Filter model — two tiers, element then discipline

37 disciplines across 5 elements. A flat 37-chip row is unusable at 390px, so the filter is two tiers
and the second is revealed by the first:

1. **Element ring** — the five у-сін elements (Wood · Fire · Earth · Metal · Water) as chips, each
   labelled with its own name and coloured with its **ink twin** (`--wood-ink`, `--fire-ink`,
   `--earth-ink`, `--metal-ink`, `--water-ink`). Single-select; selecting the active one clears it.
2. **Discipline chips** — only the selected element's disciplines (6–8), multi-select. Clearing the
   element clears them.

No element and no discipline selected = **everything**, which is the landing state: a visitor who does
not yet know the vocabulary must not face an empty page demanding a choice.

**Selected chip = `--take` border + `--take-lo` wash** (the treatment the `state-tabs` and
`s/{Slug}/classes`' segmented control already use), with the element ink left on the label so a
selected chip still says which element it is. The first implementation used
`border-color: currentColor` over `--paper-2` and was **invisible on the live page** — element ink is
a low-contrast hue against the chip's own outline, so selection and identity were competing for one
channel. The component test passed throughout, because it asserted `aria-pressed`; a selection only
assistive tech can perceive is not a selection. Found by screenshot, which is the half a bUnit
assertion structurally cannot cover.

There is **no free-text search box**, deliberately. `SearchPractitionersQuery` has no name predicate,
so a text field would either do nothing or invite a client-side filter over one loaded page — a search
box that silently searches less than the list is worse than no search box. Named as a gap below.

### Filter state lives in the URL

`?element=Wood&disciplines=Vinyasa,Flow`. A filtered directory is a shareable and indexable thing; a
filter held only in component state produces one URL for every view of the page, which is the
difference between a directory and a toy. Parsed on `OnParametersSetAsync`, written with
`NavigationManager.NavigateTo(..., replace: true)` so filtering does not stack history entries a
visitor must press Back through.

## Colour law

The discipline tag carries the **discipline name as text**; element colour is a secondary encoding on
top of it, never the signal by itself (page-canon §9 / the self-review rule "status conveyed by
icon/text + colour, never colour alone").

It must use the **ink twins**, not the raw element tokens. `--metal` is 2.21:1 on `--paper` and the
other four also fail AA as label text — the defect fixed in #3595, which added `--wood-ink` /
`--fire-ink` / `--earth-ink` / `--metal-ink` / `--water-ink` for exactly this use. Raw `--wood` etc.
remain correct for fills and hairlines and are wrong here.

> The existing `.disc-tag--<element>` convention in `pages/practitioner/find-space/mockup.html` and
> `pages/admin/practitioners/mockup.html` uses the **raw** tokens as text colour and predates #3595.
> This page does not copy it. `.disc-tag` has no CSS in the shipped app at all — see
> *Discrepancies / backlog*.

## Required states

| State | Behaviour |
|---|---|
| **initial loading** | Row skeletons at the final row height — the filter bar is already interactive above them (zero layout shift when results land). |
| **ready** | Result rows, newest-irrelevant order = the repository's own order; each row links to `/p/{Slug}`. |
| **empty (no filter)** | "No practitioners have published a profile yet." No action offered — a visitor cannot fix this. |
| **empty (filtered)** | "No practitioners match this filter." + a **Clear filter** key, which is the one relevant next move. Distinct copy from the unfiltered case: the two are different facts about the world. |
| **error** | Inline message + **Try again** (re-runs the same query); the filter bar stays usable. |
| **background refresh** | Re-filtering swaps rows without a full skeleton flash: skeletons only on first load. |
| **unauthorized / forbidden / tenant** | N/A — the surface is anonymous and platform-scoped. Stating this is the point; a public page with a 403 branch is a page someone mis-scoped. |

## Paging

`pageSize` 24, and a **Show more** key that grows the window to the next 24 rather than fetching an
offset page. `IDiscoverClient.SearchPractitionersAsync` exposes no offset, the repository already
materialises every active profile in memory before paging
(`EfPractitionerProfileRepository.SearchAsync:54`), and re-requesting a larger window cannot produce
the duplicate-or-missing row that offset paging over an unordered read can. It is the honest shape at
this scale and a wrong one at ten thousand profiles — see the backlog note.

There is no "N results" count, because there is no total-count read (above). A count that silently
means "how many I have loaded so far" is a precise false fact.

## Responsive

Single column throughout; rows are full-bleed within a `max-width: 640px` shell, matching
`s/{Slug}/classes`. Filter chips wrap. Touch targets ≥ 44px on chips and rows (the whole row is the
link, not just the name). Body ≥ 16px. No hover-only affordance — the row's link is the row.

## Localisation

All copy via `IStringLocalizer<PublicResource>` (`Directory.*` keys), en + uk. Discipline **names**
come from the taxonomy's `NameUk` when the culture is uk (`DisciplineDisplayName`), not from resx —
the taxonomy owns them.

**The locale switcher is not added here.** #3600 (in flight, PR #3608) moves `FlowLanguageSwitcher`
into `LandingLayout` for every public page; adding a second one on this page would collide with it and
then double-render. If #3600 lands first this page inherits it for free, which is the correct
dependency direction.

## SEO

`<PageTitle>` + meta description + `<link rel="canonical" href="{BaseUri}practitioners">` — canonical
is **unfiltered**, so the 37 filter permutations do not present themselves as 37 pages of near-identical
content. `JsonLdSchemas` carries no `ItemList` today; emitting one for the result set, and the
sitemap entry for this route, belong to the epic's own SEO sweep (#3606) rather than being invented
here in a second place.

## Discrepancies / backlog

- **#3599 (this) ships practitioners only.** The studio half needs (a) an owner ruling on what makes a
  studio publicly listable and (b) a `Tenant` listing flag + a cross-tenant read. Filed as a follow-up
  under epic #3598.
- **No free-text search.** Requires a name predicate on `SearchPractitionersQuery`; today the repository
  filters in memory, so a `LIKE` would want a real index first.
- **`SearchAsync` materialises every active profile** before filtering and paging — JSONB discipline
  columns are not translatable to SQL. Fine at present scale, and the first thing to fix when the
  directory is genuinely large. Not introduced by this page; recorded because this page is what makes
  it a *public* hot path for the first time.
- **`.disc-tag--<element>` is dead markup in the shipped app**: `FindSpacePage.razor:62` renders it,
  no stylesheet anywhere defines it (its own `FindSpacePage.razor.css` has 0 occurrences against 4 for
  `.fsp-tile`), so those discipline tags ship with no element colour at all while the mockup shows
  them coloured. Separate bug, filed against `/practitioner/find-space`, not fixed here.
- The `/practitioners` **route** and the `/practitioners/*` **JSON endpoints** share a prefix without
  colliding (different path templates). Worth knowing before anyone adds a `GET /practitioners` root
  endpoint, which *would* collide with this page.
