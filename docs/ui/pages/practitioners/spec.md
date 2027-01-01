# Practitioner directory (`/practitioners`) — page spec

> **D52-K14 N4 (owner 2026-11-09, #9873; boards `NeuControls`, `PractitionersPhone`):** the switcher Усі · Викладачі · Простори is the K7 view switch — `FlowSegmented` (`role="radiogroup"`, each cell `role="radio"`, `aria-checked`): a recessed track and one raised pill that glides under the chosen label (K10e); the totals stay in the labels («Викладачі 171») and are absent while a chip or filter narrows the list. The cells share the track equally (the board draws them content-sized).

> **D36 (DEC-311, owner 2026-10-13):** this is the catalog of teachers and spaces — a switcher Усі · Викладачі · Простори, a card is the head of `/p` or `/s`, the chips «Онлайн», «Є місця сьогодні», «Зали погодинно»; the route stays `/practitioners`.

| field | value |
|---|---|
| **Route** | `/practitioners` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Public/CatalogueView.razor` (the page, drawn by the site and by the app); the head and the prerender are `src/Web/FlowOS.Web/Components/Pages/Public/PractitionerDirectoryPage.razor`; the app's page is `src/App/FlowOS.App/Components/Pages/CataloguePage.razor` (#13973) |
| **Layout** | LandingLayout |
| **Auth** | anon (`@attribute [AllowAnonymous]`) |
| **Archetype** | Tenant-Mobile (public discovery surface) — the same stance as [`../s/[Slug]/classes/spec.md`](../s/[Slug]/classes/spec.md): no `FlowDock`, no admin chrome, no Radzen |
| **Board** | `canvas/PractitionersPhone.html`, `canvas/Practitioners.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 |
| **Canon** | page-canon §8 (required states) · §8a *Content Hub hosted page* (the discovery graph this page is the entry to) · component-canon §2 (discipline/element colour) |
| **Status** | catalog cards + «Усі» switcher for #7574 (D36); spec-first for #3599 (epic #3598); studios section spec-first for #3610; location filter spec-first for #3888; filter bar layout for #5488 (epic #4977); entry by intent for #6675 (epic #6670); **two feeds switched by a `FlowRing` for #6706** — reverses #6675's rejection of a Studios tab; **collapsible filter bar on phones, per-feed centred epilogue, «Навчальні простори» for #6720** |

## In the app (#13973)

The Android app draws the same page at the same address, for the signed-in person. Three things differ: «Записатися» opens the class as a sheet over the list and «back» returns to the list with its filters; «Залишити запит» opens the person's own form (`/me/requests?new=1`); the closing line *Supply-side entry* is not drawn, because the person has an account. A read that fails says so in place of the cards, with «Спробувати ще раз».

The catalogue, `/classes` and its pages included, stands outside the frame of the app (D52-S7, #14008): no dock, and the public head for a signed-in person, «‹» · wordmark · «home». «☰» is not drawn: its sections are pages of the site (owner, 2027-01-01). «‹» is the phone's «back», or «Актуальне» when the page was opened by a link; the keys of an open class still stand in the dock.

## Purpose

The public **entry point** to the discovery graph. Before #3599 the homepage linked only to
sign-in / register / legal / bring-flowos, so an anonymous visitor could reach a practitioner's
`/p/{Slug}` **only by already holding the link** — the platform had a discovery API and no way in.
This page is that way in: browse the active practitioners, narrow by discipline and locality, open a
profile — and, since #3610, browse studios too.

**It is not `/discover`.** `/discover` is an *authenticated* route that redirects into the Стрічка
feed ring (#1986, [`../discover/spec.md`](../discover/spec.md)) — the ring is a projection of *your*
world and presupposes a session. This page is the anonymous half, and the two do not merge: a visitor
has no feed to project into. The distinguishing fact is auth, not vocabulary.

**Scope — practitioners AND studios, two independent feeds of one page (#3610; split into two feeds by #6706 — *Two feeds, one ring* below).** #3599 shipped
practitioners only, because listing a studio required an owner ruling first: `Tenant` carries no
"listed in the public directory" flag, so a naive listing of Active tenants would publish every studio
that exists, including one that never intended a public presence. **Owner ruling (2026-08-05):
de-facto opt-in** — a tenant that already has a public surface (a published Content Hub page, or a
bookable class) is treated as publicly listable. There is deliberately no separate consent flag on
`Tenant` and no studio-settings toggle; listability is *derived* from existing published content, not
*declared*. See *Domain grounding — studios* below.

**Since #4966 the page also carries ONE supply-side affordance.** The Purpose above defines this page
entirely from the visitor's side, and that was a deliberate scope, not an oversight — but it made
`/practitioners` the only public page showing practitioners at all, and therefore the page a teacher
lands on when they go looking for evidence that FlowOS accepts new practitioners, with nothing at the
end of it. See *Supply-side entry* below. The demand-side reading of this page is unchanged and stays
primary; the affordance is an epilogue, not a second purpose.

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
- Result: `PractitionerSearchResultReadModel(ProfileId, DisplayName, ProfileSlug, Disciplines, ActorId)`,
  where `DisciplineSearchItemDto(Name, Element)`. No bio, no location — the row shows what the read
  model carries and nothing more. **`ActorId` (#5455)** is the one addition to this shape: the face is
  a person-level fact, not a practitioner-profile one (the same distinction `/p/{Slug}`'s own hero
  draws — see *Row avatar* below), so the query result carries the actor id it is resolved by rather
  than the avatar itself.
- **Platform-scoped, not tenant-scoped** (`PractitionerDbContext` has no `TenantId` filter —
  `PractitionerProfile` is `IPlatformOwned`), which is what makes a cross-studio directory legitimate
  at all. Only `Status == Active` profiles are returned
  (`EfPractitionerProfileRepository.SearchAsync:44`), and since #5423 profiles belonging to an
  **internal account** are excluded too — in the same SQL predicate, not afterwards, so the candidate
  window is not silently under-filled the way the Studios section's is (*Discrepancies / backlog*).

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

## Domain grounding — studios (#3610)

Also **in-process**, and also a fresh-scope Web composition (ADR-0014), matching `PublicScheduleClient`'s
own shape rather than the practitioner side's single-handler call — the listability read genuinely spans
three modules, so there is no one module's handler to call:

- `IPublicStudioDirectoryClient.GetListableStudiosAsync(skip, take, ct)`
  (`src/Web/FlowOS.Web.UI/Platform/PublicStudioDirectoryClient.cs`) composes, in one DI child scope:
  1. `ITenantRepository.ListActiveAsync(skip, take, ct)` — a page of **candidate** tenants (`Status ==
     Active`). New method; no prior enumeration of all tenants existed.
  2. `IContentPageRepository.ListTenantIdsWithPublishedPageAsync(candidateIds, ct)` — which of those
     candidates has ≥1 `ContentPage` with `Status == Published`. New method, returns a set (membership
     only — a tenant with 10 published pages must not count 10 times).
  3. The existing `IScheduleSlotRepository.GetBookingOpenByTenantIdsAndDateRangeAsync(candidateIds, now,
     now+90d, ct)` — which candidates have ≥1 `BookingOpen` slot starting in that window. No new
     Scheduling method; this one already existed for the tenant-scoped calendar read and needed only a
     wider `tenantIds` list. 90 days, not the 14-day discovery window `PublicScheduleClient` uses for
     "what can I book this week" — this is a one-time listability signal, so it must not read a studio
     that has only published next month's schedule as unlisted today.
  4. `Listable(tenant) := tenant.Id ∈ publishedSet ∪ bookableSet` — the ruling above, expressed as a set
     union over real data, not a stored flag.
- Result: `StudioDirectoryListItemDto(Name, Slug, AddressLocality)` — the same public fields already
  exposed via `/s/{Slug}/classes`'s `StudioNapProfile`; nothing new is leaked by this feature.
- **Not platform-scoped like the practitioner read** — `ContentPage` and `ScheduleSlot` are
  `ITenantOwned`, so the bulk queries filter by an explicit candidate `TenantId` list rather than
  scanning cross-tenant; `Tenant` itself has no tenant marker (it *is* the tenant).
- `GetListableStudiosAsync(take, ct)` returns `(Items, HasMore)`, not a count. `HasMore` compares the
  **candidate** total (`ListActiveAsync`'s own `TotalCount`) against `take` — it answers "are there more
  Active tenants beyond this window", not "are there more listable studios", because the latter has no
  count to read. A window can therefore return zero rows and still report `HasMore: true`; see
  *Discrepancies / backlog*.

## Entry by intent (#6675)

Measured on staging 2026-09-30 (epic #6670, an external designer's review of the public entry): a row
was name + discipline tags — nothing said what a click does; the city chip did not show whether it was
selected; there was no way to find someone by name; the page was titled «Викладачі» but also listed
studios; and the copy mixed «викладачі» and «практиків». Decisions, each recorded so a later reader
does not re-litigate them:

**One name for the page: «Викладачі й студії» / *Instructors and studios*** (`Directory.Title`,
`Directory.PageTitle`). It lists both, so the title says both. (#6675 also rejected a separate Studios
tab, on the ground that splitting would duplicate the filter bar — **reversed by #6706**, owner ruling
2026-09-30: *Two feeds, one ring* below, where the two feeds keep ONE city filter and differ only in
what else they carry.) **One vocabulary: «викладач»** everywhere on the page
(`Directory.EmptyFiltered`, `Directory.Error` said «практиків»). The neutral resx follows: *instructors*.

**Name search (`?q=`), first in the filter bar, narrows the Practitioners section only.** Its visible
label says so («Пошук викладача за іменем») — the same honesty the discipline filter already needs
(*Location filter* above). Studios are deliberately not name-searched here: `ITenantRepository.ListActiveAsync`
has no name predicate and adding one is a Platform-module change for a list of ~a dozen rows; named as a
gap below. The predicate is `SearchPractitionersQuery.NameContains` — a case-insensitive, trimmed
`Contains` applied **in memory next to the discipline filter** (`SearchAsync` already materialises every
active profile — *Discrepancies / backlog*), so it adds no new read and no index. Written to the URL
(`?q=`, `replace: true`), unlike the discipline picker's own internal search, because it is selection
state that changes the result set.

**City picker: a labelled group, and selection that does not rely on colour.** The chip row gains a
visible label («Місто») and the selected chip a leading **check mark** in addition to the existing
`--take` border + wash, so the state reads without the wash (page-canon self-review: never colour alone).
`aria-pressed` is unchanged. Options still come only from listable-tenant localities.

**Row shape: face, name, disciplines, and a trailing chevron — NOT city, NOT next class.**
The issue proposed city and next class and left the decision to this task. Both are dropped, for reasons
the domain gives, not for effort:

- *City.* `PractitionerSearchResultReadModel` has no location, and a practitioner has none of its own —
  the only tie is `StudioCollaboration.TenantId`, and one practitioner can collaborate with studios in
  several cities. A row would have to pick one arbitrarily or list several; the locality **filter**
  already answers "who teaches in Київ" without the row asserting a single city it cannot honestly hold
  (the same reason *No trial-offer mark* below gives).
- *Next class.* Needs a Scheduling read per row, across a practitioner's collaborations and own
  occurrences, for up to 24 rows — an N+1 across module boundaries on the public hot path, for a value
  that changes hourly. The profile (`/p/{slug}`) is one tap away and shows it correctly.

Instead the row ends in a trailing **decorative chevron** (`aria-hidden`, `--take-ink`), the row itself
remaining the one link (no second tap target). #6675 first shipped it as a text label — **«Профіль ›»** /
**«Сторінка студії ›»** — to answer «explicit label for the action»; **owner ruling 2026-09-30 (#6706): the
text labels are removed, the chevron stays.** The row's accessible name is its name text, as for any
linked row; `Directory.Row.Profile` / `Directory.Row.Studio` are deleted.

**Count: stays visually hidden.** The issue proposed a visible count above the list. Owner ruling
2026-09-09 (#5489, *Result count* above) retired exactly that, and nothing in the measurement contradicts
the ruling — a sighted visitor sees the rows change. Not reversed here; `Directory.Count.*` remain in
use by the `.sr-only` announcement. Revisit only with the owner.

**Filtered-empty names what to relax.** `Directory.EmptyFiltered` + `Directory.EmptyFiltered.Relax` — «Немає викладачів за цими умовами.
Спробуйте прибрати: пошук за іменем, місто.» — the tail (`.pd-relax`) lists only the filters actually active (name search, city,
discipline), so the visitor is told which lever to pull rather than that "the filter" failed. The
**Clear filter** key stays (it now also clears `q`).

**Supply-side epilogue carries the intent.** The link becomes
`/account/sign-in?intent=teach`. `intent` is the registration-door contract the epic's #6672
defines for every public CTA, and this page only *emits* it. #6673 made the door read it (see
[`../account/sign-in/spec.md`](../account/sign-in/spec.md) → *Registration intent*). `source=practitioner-directory`
was dropped in the same change: nothing ever read it, and `signup_complete` now carries `intent` in its place.

## Two feeds, one ring (#6706)

Owner ruling 2026-09-30: the page stops being one scroll of two lists and becomes **two feeds — «Викладачі»
and «Студії» — switched by a `FlowRing`** ([`../../components/FlowRing/spec.md`](../../components/FlowRing/spec.md),
the same primitive the Стрічка ring uses). This **reverses** #6675's "a separate Studios tab was rejected"
— that rejection rested on "the locality filter narrows both, so splitting duplicates the filter bar",
and the answer here is that it does not: the city filter is **one** control that both feeds carry, and
what each feed adds is exactly what only it can use.

**Structure (mobile-first, one column, `max-width: 640px`).** **No visible title or subtitle** (owner ruling 2026-09-30 — the ring is the first thing under the site
header; the `h1` `Directory.Title` stays as `.sr-only` for SEO and screen readers, `Directory.Subtitle` is
deleted) → the ring → the **active feed's own filter bar** → the active feed's rows / states → the supply-side epilogue
(`.pd-forprac`, rendered under either feed; since #6720 its copy and intent follow the feed — *Per-feed epilogue* below). Exactly one feed is on screen.

**The ring.** `FlowRing` (Variant `Feed`), two cells, `ActiveId` = the active feed, `OnActivate` navigates.
With exactly two cells the component already renders the active cell plus one peek (`FlowRing.razor`, #2026),
so this page adds no ring geometry and no adapter: `Items` are two `FlowRingItem`s with **no `Count`**
(a total does not exist — *Paging*; a window-honest number on a navigation cell would promise one),
labels `Directory.Feed.Teachers` / `Directory.Feed.Spaces` (#6720 — «Навч. простори», the ring-cell form of «Навчальні простори»; see *Copy: «Навчальні простори»* below), peek `aria-label` `Directory.Feed.Switch`, `AriaLabel` `Directory.Feed.AriaLabel`. It sits
**flush under the site header — no top padding on `.pd-shell`** (owner ruling 2026-10-01), the way the Стрічка ring sits under its top bar — in flow (not sticky — the list under it is short and the page has no shell
chrome to share a sticky stack with).

**Which filters each feed carries** — each feed shows only the controls that can act on it, which is what
the one-page version could not say without a label (*Entry by intent* above, *Location filter* below):

| Feed | Filter bar | Empty-filtered relax list |
|---|---|---|
| **Викладачі** (default) | name search · city · discipline — unchanged | name, city, discipline |
| **Студії** | **city only** | city |

The discipline filter and the name search are **not rendered** on the Studios feed (they never narrowed
it), so the labelling that used to explain their scope («…викладача за іменем») is now simply true of where
they appear and is kept as is.

**URL.** `?feed=studios` selects the Studios feed; **absent = Викладачі** (the canonical, indexable state —
`rel=canonical` stays the bare `/practitioners`, so neither `feed` nor any filter creates a page of its own,
*SEO*). Every other parameter (`locality`, `q`, `disciplines`) **is kept when the feed changes**: city
carries across because it is the same filter in both feeds, and `q`/`disciplines` are simply inert under
Студії and **restored** when the visitor returns, instead of being silently dropped. Switching writes with
`replace: true`, like every filter change here. An unknown `feed` value behaves as absent.

**Loading.** Only the **active** feed reads. A feed's load is keyed by the parameters that feed reacts to
(teachers: disciplines + locality + name; studios: locality), and a feed that has not been opened is never
loaded — opening the page on Викладачі issues no studio read, and the localities list (shared by both) is
the only read both paths make. Returning to a feed whose key is unchanged does not reload it. Skeletons
and the window/«Показати ще» paging are per feed and unchanged (*Paging*).

**Clear.** On Студії the filtered-empty **Clear filter** clears **city only** (it is the only filter that
feed has; clearing `q`/`disciplines` there would change a feed the visitor is not looking at). On
Викладачі it still clears all three.

**Not added:** counts on the ring cells, a third cell, sticky ring, swipe-between-feeds beyond what
`FlowRing` already does, and any new read or richer row (city / next class — still rejected, *Entry by
intent → Row shape*).

## Catalog cards and the «Усі» switcher (#7574, D36-P1…P4, DEC-311)

**Board:** `canvas/PractitionersPhone.html` (390 px), `canvas/Practitioners.html` (1440 px) — via `board-index.md`. This section
**supersedes** *Two feeds, one ring* (#6706) and the row shapes of *Entry by intent* and *Studios section*: the page is one catalog
whose switcher has three cells and whose entry is a card, not a row. Everything those sections say about filters, paging, empty/error
states, the epilogue and the URL keeps holding unless this section says otherwise.

**Switcher.** `Усі · Викладачі · Простори` (`role="tablist"`, the board's pill). `?feed=` is absent for «Усі» (the default, the canonical
URL), `teachers` or `studios`; `?feed=studios` keeps meaning what it meant. A cell carries a count on the board (171 / 77), and since #8389 the page draws it: «Викладачі» and «Простори» show the total of their list for the **city alone**, read by `IDiscoverClient.CountPractitionersAsync` and `IPublicStudioDirectoryClient.CountListableStudiosAsync` — the same reads the lists use, unwindowed, so the number and the list cannot differ. **No number is drawn** when a chip is on (it narrows the window already read), when the name search, a discipline or an amenity narrows a list, or when the read fails (D52-S5: no data → hide); «Усі» carries none, as on the board. A number that means «loaded so far» is never drawn.

**Card = the head of `/p` or `/s`** (D36-P2/P3): a cover — the **main photo under a scrim**, or **the discipline aura without one** (#9108, DEC-177; boards `PractitionersPhone`/`Practitioners`, dark: `…Dark`; the boards draw the aura, a real photo takes its place under the same scrim), a round avatar (teacher) or a square sign (space) over it, the eyebrow
(`Викладач · місто · N років` / `Студія · район`), the name, the disciplines, then **up to two nearest classes** and the key row
(«Записатися — найближче …» + «Сторінка →»). A card shows only what the page shows — no catalog-only fields. Data comes from the head
of the page itself: city and years from the practitioner profile (#7572), the locality from the tenant, the classes from
`IPublicScheduleClient.GetCatalogScheduleAsync` — **one batch read for the whole window** (#7573), never one per card.

**A space's cover (#13032)** is the photo its own page opens on: the first of its gallery (with its cover focus), or a hall's photo when
the gallery is empty; with neither, the aura.

**Not drawn yet (no source, so no pixel — each is its own issue):** the follower and
class counts in the head (D36-P4 hides them on the phone anyway), the place line («Онлайн і на Подолі»), the space type, and the
conditions line (D19-S3 — «показывается, когда появится публичный read model»; there is none).

**Nearest classes.** The row is the shape of a row of `/p` / `/s`: day · time · class · who/where · price, or `N місць`, or `У чергу`
when 0 free (`CatalogClass.FreePlaces`). A card with no class has no class rows and no «Записатися»: only «Сторінка →».

**Hourly rental (D19-S7).** A space with `Rental` shows eyebrow «Зали погодинно · район», the line `N зали · до N людей · від N ₴ / год`
instead of disciplines, free windows as rows («15:00–18:00 · Малий зал вільний · 3 год · денний тариф»), and the key
«Знайти вільний час» with `сьогодні вільно N год`.

**Chips** (after the city picker; toggles with `aria-pressed`, query values `online=1`, `today=1`, `rental=1`):
«Онлайн» (`HasOnline`), «Є місця сьогодні» (`HasPlacesToday`), «Зали погодинно» (`Rental` present — narrows to spaces). They narrow the
**window already read**, not the whole catalogue: the schedule is read for the page, so a chip never costs a read of everyone. «Показати ще»
therefore widens the window and the chip applies to it again.

**«Усі».** Teachers and spaces in one list, ordered by the start of the nearest class (earliest first; a card with no class after all
that have one; ties by name). The order is data, not drawing — the board shows no rule. «Усі» carries the city picker and the chips;
the name search, the discipline filter and the amenity filter narrow one list each and appear only under their own cell.

**«Викладачі» and «Навч. простори».** Each reads by the name on the card — case-insensitive, the id last (#11449). The window of the first 24 is cut from that order, so *which* teachers it holds is the same on every read; it was cut from the order of an id (a Guid), and the page then re-sorted only «Усі». The JSON search (`GET /practitioners/search`) pages over the same sequence.

**Heading and grid.** The board draws «Каталог» as a visible `h1` again (34 px phone, 48 px desktop) — this overrides #6706's `sr-only`
title. From 1024 px the cards sit three across (`repeat(3, minmax(0,1fr))`, shell up to 1200 px); under it, one column.

**Not a fixed window.** #6824's fixed-height scroller (component-canon §6e) is gone from this page: the board draws a grid of cards that the
page itself scrolls, with «Показати ще» under it. `PublicListFixedWindowCssGuardTests` was removed with its last window (#12443).

**Phone (D36-P4).** The same cards in one column with ONE nearest row; the city and the chips are ONE row under the switcher, always on screen (board `PractitionersPhone`, owner 2026-10-26 — it supersedes #6720's «collapsed by default» for them); the rest of the bar (name search, discipline, amenities) stays behind the toggle, which now sits below that row.

## Row avatar (#5455)

Each Practitioners row carries a **36px `FlowAvatar`** (component-canon §7 · [`FlowAvatar/spec.md`](../../components/FlowAvatar/spec.md)), decorative and `aria-hidden` — the row's own name text right beside it already carries the accessible identity, same reasoning as the studio front door's teacher row (`s/[Slug]/spec.md`, #5444/#5462). `FirstLetter` is the generated-initial fallback, never an empty box; `ImageSrc` is set only when the person has a face.

**Resolved through `IPersonAvatarClient`, batched, not per row (#2681's own seam).** The face is a person-level fact — the same client `/p/{Slug}`'s hero already calls by actor id — so this page calls `GetManyAsync` **once per load**, keyed by every row's `ActorId`, exactly as `PractitionerDiscoveryFeedSource` does for its own cell. A per-row `GetAsync` would turn a 24-row page into 24 round trips; the batch call is the whole reason `ActorId` was added to `PractitionerSearchResultReadModel` (*Domain grounding* above) rather than resolving the avatar inside the query itself, which would cross the Practitioner/Platform module boundary the read model is not allowed to cross.

**Discipline list is capped, not unbounded (#5491).** Uncapped, a practitioner's `.pd-row-disc` renders
one `.pd-disc` chip per discipline with no limit — measured on staging 2026-09-09: a 36-discipline
practitioner (of a 37-discipline taxonomy) pushed the row into a multi-line wall of text and buried the
name it belongs to. `docs/ui/components/Profile/spec.md`'s *Discipline line is contained* (#3947) solved
the same shape of problem on the profile hero, but that fix does not transfer here as-is:

- **`.pf-discs` clamps flowing TEXT** (`<p class="pf-discs">@Disciplines</p>`, one joined string) via
  `-webkit-line-clamp: 2` on a `display: -webkit-box` block. `.pd-row-disc` is not text — it is
  `display: flex; flex-wrap: wrap` holding **discrete, individually-coloured `.pd-disc` chips**
  (element-ink colour per discipline, *Colour law* above). `-webkit-line-clamp` truncates a text
  fragment; it does not apply to flex children, and forcing the row into `-webkit-box` to get the
  clamp would lose the per-chip colour boundary the row's colour law depends on.
- **Decision: a count cap of 10 (owner ask), with a stated overflow affix, not a line clamp.** Render
  the first `Directory.RowDisciplineCap` (10) chips, then — only when the practitioner has more — one
  final `.pd-disc-more` chip reading `+N` (`N` = the remainder), plain `--sumi-2`, no element colour and
  no `pd-disc--<element>` class: it names a count, not a discipline, so it carries no Wu Xing signal.
- **Order caveat, accepted rather than solved here.** The row renders `PractitionerSearchResultReadModel.Disciplines`
  in the order `PractitionerProfile.Disciplines` returns it — insertion/taxonomy order, not a
  practitioner-declared "these are my main ones" ranking; no such ranking exists on the aggregate. A
  count cap therefore privileges whichever disciplines were added first, not necessarily the ones the
  practitioner would pick to show. Recorded as a known limitation rather than blocking this fix on it:
  the alternative (a practitioner-authored priority order) is a domain change out of scope for a row
  overflow bug, and even a lower-fidelity cap is strictly better than an unbounded wall of text.

**No discipline aura on this row.** `FlowAvatar`'s `Disciplines` parameter (nebula hue) is left unset, matching the studio teacher row's own choice — a list row is a smaller, denser context than the profile hero, and the aura's own render cost already degrades below `IconSizeThreshold` (~36px, `FlowAvatar/spec.md`) for exactly this reason.

**Lazy-loading is not claimed here.** `FlowAvatar`'s photo variant carries `loading="lazy" decoding="async"` on an SVG `<image>`, which `#5462` measured to be inert — the attribute is honoured by nothing yet (`FlowAvatar/spec.md` → *Behaviour*). This page inherits that fact rather than asserting network-defer behaviour the component does not provide.

## Filter model — flat, searchable, colour-grouped (fixed #4007)

The filter below applies to the **Practitioners** section only. Studios have no discipline taxonomy to
filter by — listability is derived from published content, not tagged with a practice — so the Studios
section (below) is an unfiltered list, same shape as the practitioner directory's own unfiltered
landing state.

**Superseded design (#4007).** This section originally specified a two-tier filter — an "element ring"
of five chips labelled Wood/Fire/Earth/Metal/Water, revealing that element's disciplines once picked.
That design **violated the Wu Xing suppression rule**
([`avatar-nebula-ring.md` § Wu Xing suppression rule](../../../product/avatar-nebula-ring.md)): element
names must never appear as visible text, ARIA labels, or group headings anywhere. `DisciplineChips`
(`docs/ui/components/DisciplineChips/spec.md`, now superseded by `DisciplineMultiSelect`, FlowOS#4104 —
this page's own component choice is recorded below, FlowOS#4110) already solved the same "too many
disciplines for one flat row" problem the suppression-compliant way — a searchable flat list, coloured
by element with no group label — so the practitioner directory now follows that established pattern
instead of inventing a second, non-compliant one.

37 disciplines across 5 elements, presented via `DisciplineMultiSelect` in `Dropdown` mode (FlowOS#4118
— see § Component choice below): a trigger showing an `N обрано` summary opens a panel with its own
leading-icon search, a select-all row, and one checkbox row per discipline, each carrying a small
element-identity dot as the colour signal (component-canon §2). No element grouping, no element
heading, no element name anywhere — the dot's colour is the only element signal.

No discipline selected = **everything**, which is the landing state: a visitor who does not yet know
the vocabulary must not face an empty page demanding a choice. The page's own `.pd-clear` control
(shown once any filter — discipline or location — is active) resets both dimensions in one action;
`DisciplineMultiSelect`'s own select-all checkbox additionally offers "select every discipline"
explicitly, a distinct action from clearing back to the implicit "show everything" state.

**The filter row wraps, and the control is bounded, not full-width (FlowOS#5475).** `.pd-filter` is a
flex row holding the select and `.pd-clear`, and the select had **no width of its own** — so as a flex
item it sized to `max-content`, whose widest line is the uppercase label `ФІЛЬТР ЗА ДИСЦИПЛІНОЮ` rather
than its value. The panel is pinned to that root, so it opened **152px wide on every viewport** —
narrower than its own option rows, showing 37 disciplines through a 140px window with a scrollbar on
both axes. The floor width now lives on the component (`min-width: min(280px, 100%)`, component-canon
§2), which is the only place that can hold it for every call site. Two consequences are this page's:
the select is **280px, not the row's full 600px** — the proportion rule's own answer for a
single-value trigger — and `.pd-filter` carries `flex-wrap: wrap`, because at 390px a 280px select and
the clear button no longer share a line. The clear button drops below rather than forcing a horizontal
scroll on the page (measured: `documentElement` 390→390 with the filter active).

The component's internal search filters the **loaded taxonomy client-side** (37 static entries, not a
network call), which is a different thing from the practitioner search itself: `SearchPractitionersQuery`
still has no free-text name predicate, so there remains no way to search practitioners *by name* — only
to narrow the discipline list that then filters practitioners. Named as a gap below.

### Component choice — `DisciplineMultiSelect`, `Dropdown` mode (FlowOS#4118)

**Superseded ruling (FlowOS#4110, 2026-08-15 morning): DEFER, not migrate.** `DisciplineMultiSelect` was
judged built for a *save-your-selection editor* (settings, onboarding) — collapsing this page's
always-visible, full-width filter bar behind a `Dropdown` trigger or a bounded `Inline` scroll panel was
ruled to work against the scannability #4007 was written to preserve, and no mode existed for an
always-open, non-scrolling, full-width wrap of toggle chips.

**Reversed the same day (FlowOS#4118, owner ruling): migrate onto `DisciplineMultiSelect` (`Dropdown`
mode) after all.** The trade-off #4110 flagged — a collapsible trigger, not an always-visible row — is
now the *deliberately chosen* shape, not an accidental side effect of reusing the component: it matches
a filterable-checkbox-list reference the owner asked for directly, applied consistently across every
discipline picker in the app rather than leaving this page as the one bespoke exception. `.pd-chips`
(the bespoke horizontal wrap-chip markup #4110 kept) is retired; the page composes `DisciplineMultiSelect`
directly, wired to the same `?disciplines=` URL state as before (`OnToggle`/`OnToggleAll` call the
page's existing `Navigate` helper). The location filter (`.pd-location`, single-select, no element
colour) is unaffected — it was never a `DisciplineMultiSelect` candidate.

### Filter state lives in the URL

`?dir=<direction key>` (#7687, D51-L4) is the landing's «Знайти →»: a key of the discipline catalogue's nine directions. It narrows both lists — the teachers who teach one of its disciplines (together with `disciplines=`), and the spaces that welcome one of them — under every feed, «Усі» included. An unknown key is dropped; the direction's name is the first entry of the collapsed «Фільтри» summary, and «Очистити» removes it.

`?disciplines=Vinyasa,Flow&locality=Kyiv` (plus `q`, and `feed=studios` for the Studios feed — *Two feeds, one ring*). A filtered directory is a shareable and indexable thing; a
filter held only in component state produces one URL for every view of the page, which is the
difference between a directory and a toy. Parsed on `OnParametersSetAsync`, written with
`NavigationManager.NavigateTo(..., replace: true)` so filtering does not stack history entries a
visitor must press Back through. The search field's own text is **not** persisted to the URL — it only
narrows which chips are visible, and is not part of the selection state.

## Filter bar (#5488)

**Decision: the two filters share one row from desktop up, plain `flex-wrap`, no explicit
breakpoint.** Before this task `.pd-location` and `.pd-filter` were two full-width blocks, stacked
unconditionally at every viewport — measured on staging 2026-09-09: `.pd-location` at `y=170 h=44`,
`.pd-filter` at `y=234 h=62`, both 600px wide at 1440/1280 and 350px at 390. They read as two
unrelated controls stacked by accident rather than one filter bar, which was the visual defect —
misleading given the locality chips already narrow **both** sections while the discipline select
narrows Practitioners only (*Location filter* below), a relationship the accidental stacking did
nothing to clarify and arguably obscured further.

Both now sit inside `.pd-filterbar` (`display:flex; flex-wrap:wrap; align-items:flex-start;
column-gap:16px; row-gap:12px`), each with its own bottom margin removed (the wrapper owns it). No
`min-width` media query decides the split: the row shares a line whenever the two controls' real
rendered content fits inside it, and falls back to stacked whenever it doesn't — the same mechanism
that already governs whether `.pd-filter`'s own Clear button sits beside or below the discipline
select (#5475, below). This is what "degrade by wrapping, not by squeezing" (this task's own
constraint) means in practice: neither control is ever shrunk below its own floor width to force a
fit; the row breaks instead.

**Verified live** (not from the CSS — the DoD `flowos-cdp` raw-CDP measurement, not a visual
guess), against the real component with today's 4 staging localities (Дніпро/Київ/Львів/Одеса,
296px combined) and the discipline select at its correctly-floored 280px:

| Width | Result |
|---|---|
| 1440, 1280 | One row — combined content ≈592px against a 600px content column (`.pd-shell` max-width 640px, minus padding). Confirmed with a filter active too (Clear button visible). |
| 390 | Stacked — `.pd-filter`'s own 280px floor alone already exceeds the 350px content column, so the two can never share a line there; matches this task's own stated constraint. |

No horizontal page scroll (`documentElement.scrollWidth == clientWidth`) at any measured width, in
either state.

**A hidden dependency this task's own live check caught, and future edits to either filter must not
reintroduce: `.pd-filter` needs its own explicit `min-width: min(280px, 100%)`, not just
`DisciplineMultiSelect`'s (`.dms`, component-canon §2).** Before #5488, `.pd-filter` was a full-width
block, giving `.dms`'s `100%` term a definite 600px to resolve against. Once `.pd-filter` became a
flex ITEM of `.pd-filterbar` instead — sized to its own content, indefinite until the flex layout
settles it — `.dms`'s `100%` term had nothing definite to resolve against and silently dropped out of
the `min()`, collapsing the select to its unfloored ~152px (measured live before the fix; a CSS-only
read of `.dms`'s own rule would not have caught this, since that rule is unchanged and still correct
in isolation). Repeating the same `min-width` expression on `.pd-filter` breaks the circularity: its
own width becomes definite first, so `.dms`'s `100%` against it is no longer indefinite either.

**Consequence, decided rather than left as a surprise: `.pd-filter`'s own Clear button (#5475) can now
wrap below the discipline select at desktop widths too, not only at 390px, whenever a filter is
active.** Sharing the row with `.pd-location` leaves `.pd-filter` only ~280–300px of its own width
(not the former full 600px), which is enough for the select alone but not for the select **and** the
Clear button side by side once the locality row's own chip count is real. Verified live: at 1440/1280
with a locality selected, the select and Clear both still render on the shared filter-bar row's line,
but Clear drops to its own line beneath the select rather than beside it. This is judged an acceptable
trade — Clear is a secondary affordance, already documented (#5475) as willing to wrap under exactly
this kind of width pressure at 390px; #5488 just widens which viewports can produce that pressure.

**The relationship between the two filters is not made less clear by sharing a row — if anything the
opposite, and that was the point.** Reading them left-to-right as one bar (locality, then discipline)
is at least as suggestive of "these narrow the catalog together" as the old accidental stack was, and
does not by itself claim the two filters are interchangeable or that either fully determines the
other — that distinction still lives in copy and behaviour (*Location filter* below), unchanged by
this layout task.

### Short labels, full-width select (#6706)

Owner ruling 2026-10-01. The three field labels are one word each — **«Пошук»** / *Search*
(`Directory.SearchByName`), **«Місто»** / *City* (`Directory.City`), **«Дисципліна»** / *Discipline*
(`Directory.FilterByDiscipline`). The Practitioners-only scope that the long search label used to state
(«…викладача за іменем») is now carried by the feed itself: the name search and the discipline select exist
only under «Викладачі» (*Two feeds, one ring*), so there is nothing left for the label to disambiguate.

The discipline select is **as wide as the name search** — `.pd-filter` is `flex: 1 1 100%` and its `.dms` root
fills it — so the bar reads as a single column: search, city chips, discipline. This **supersedes the
two-filters-on-one-row layout above** (#5488): with the discipline control full-width, the city chips and the
select no longer share a line at any width. The component's own 280px `min-width` floor (component-canon §2,
#5475) is unchanged and still pinned by `DisciplineMultiSelectPanelWidthGuardTests`.

## Canon audit of the remaining details (#6716)

Follow-up to #6706. Each detail of the page that #6706 did not touch, checked against canon, with the
decision. **Change only what canon calls for** — most rows below are *keep*, and that is the finding.

| Detail | Canon | Finding | Decision |
|---|---|---|---|
| **City chips** (`.pd-chip`) | component-canon §0a, `OptionPicker` spec | A bespoke filled, bordered pill. §0a ratifies a filled chip for **`OptionPicker`'s `.opt-chip` alone** and says a filled control found anywhere else "is still the §0 violation it always was". The page re-implemented what the component already does (single select, check mark on the selected chip, `aria-pressed` → `role="radio"`). | **Change** — `OptionPicker<string>`, Inline, Clearable. See *City filter is an `OptionPicker`* below. |
| **Feed rows** (`.pd-row`) | §0.3 lines-not-boxes, §6d row law | Flat hairline line-rows, no card, no fill at rest; hover fill is pointer-only (§1a). Already the row law. | **Keep** |
| **Class prefix** (`pd-*`, not `pub-fd-*`) | §6d.5 | §6d.5 asks public list surfaces to share `pub-fd-*`, but §6d's scope paragraph **excludes this page from the first pass** ("needs its own mockup before a ruling"). A rename is churn on a page whose row shape is not yet ruled on. | **Keep**, open question for the owner — not decided here |
| **Discipline tags, avatars** | §7 (avatar, element ink) | Element ink twins, avatar with initial fallback (squircle for a place). Unchanged canon. | **Keep** |
| **Trailing chevron** | §6d.2 (the row's trailing affordance is the whole action surface) | Matches. The CSS comment still described a *labelled* action (removed in #6706). | **Keep**, comment corrected |
| **Empty / error / loading states** | §6d.2 (message + one link), page-canon §8 | `.pd-note` + a text `.pd-key` (§3, no fill); skeletons reserve the row height. Conforms. | **Keep** |
| **Supply-side epilogue** | §3 / §3a | A secondary text key under a hairline — deliberately *not* the filled public primary (*Supply-side entry*: a visitor looking for a teacher must not be pushed toward registering). | **Keep** |
| **Bar → list gap** | page-canon rhythm | `.pd-filterbar` kept its 24px bottom margin from the stacked-filters era; with the bar now one column of full-width fields the gap to the first row read as a second section break. | **Change** — 24 → 8px |
| **`sr-only` h1 / head tags** | SEO section | Unchanged by #6706 except the visible title; og/twitter/canonical still carry `Directory.Title`. | **Keep** |

### City filter is an `OptionPicker` (#6716)

The city chips are `OptionPicker<string>` in **Inline** mode, forced when there are ≤ 12 localities
(`InlineLimit`) so that a single-city catalogue still renders as a filter rather than `Static`'s
«label: value · Змінити» line; past 12 it falls to `Auto` (Sheet with search), which is what a long city
list wants anyway. **Clearable** — the component's leading chip is the explicit «Усі» / *All* (`Directory.City.All`),
selected when no city is chosen, which **replaces** the old "click the selected chip again to clear". Options
are the same listable-tenant localities, in the same order; the selected value is matched to an option
**case-insensitively** (a hand-typed `?locality=kyiv` still selects «Kyiv»). A `?locality=` that is **not** one of the options is **not a filter** (treated as «Усі» and ignored), so the
picker and the lists can never disagree; the matched option's casing is the canonical one. Selecting writes `?locality=`
exactly as before. Selection is conveyed by fill **and** the check icon (never colour alone) — the same
mark #6675 added by hand, now supplied by the component, along with `role="radiogroup"`/`radio` and arrow-key
navigation. The bespoke `.pd-chip`, `.pd-chip-check` and `.pd-location*` rules are deleted. **One local override:** the picker's label is
sentence-case with 18px top padding (its form-field voice), so `.pd-city ::deep .op-label` gives it `.pd-field-label`'s
treatment (10.5px uppercase, 4px below) — the three labels in the bar read as one family; the chips themselves stay untouched.

## Collapsible filters, per-feed epilogue, «Навчальні простори» (#6720)

Owner asks 2026-10-01, follow-up to #6706/#6716. Three changes, no new read.

### Filters collapse on a phone

Measured on the shipped page at 390px: ring, then name search + city chips + discipline select —
the bar alone is ~half of the first screen, and the first row a visitor came for starts below the fold.
On a phone the bar therefore sits behind **one toggle**.

| Question | Decision |
|---|---|
| **Where it applies** | `max-width: 640px` only — the shell's own column width, below which the page is a phone. Above it the bar is always open and the toggle is not rendered to the eye or to assistive tech (`display: none`). Decided in CSS, not by the server: a server-rendered page does not know the viewport, and a JS probe would flash the bar open first. |
| **Default** | **Collapsed** (since #8389 the city and the chips are outside the collapse — see *Catalog cards*, Phone), on every load — including a load that arrives with filters already in the URL. The complaint is the space the bar takes, and an active filter is not hidden by collapsing it (next row). |
| **State** | Component state (`_filtersOpen`), **not** the URL: it is how the page is being looked at, not what it lists — the same line the spec draws for the discipline picker's own search text (*Filter state lives in the URL*). It survives a filter change and a feed switch (same component instance), and resets on a fresh load. |
| **The toggle** | One full-width text key above the bar (`.pd-filters-toggle`, §3 — no fill, no border), 44px tall: the `filter` icon, «Фільтри» / *Filters* (`Directory.Filters`), and a trailing chevron (down = collapsed, up = open). `aria-expanded` + `aria-controls` name the bar; the chevron and icon are decorative. |
| **What a collapsed bar still shows** | The **active filters, as text, on the toggle itself** (`.pd-filters-sum`): in the bar's own order — the name search in «…», the city, then the discipline (its name when one is selected, «дисциплін: N» / *disciplines: N* — `Directory.Filters.Disciplines` — when several). Joined by « · », one line, ellipsis when it does not fit. Nothing when no filter is active. Under «Навч. простори» only the city is listed — `q`/`disciplines` are inert there (*Two feeds, one ring*) and a summary that named them would claim they narrow that feed. When the bar is open the summary is not shown: the controls say it themselves. |
| **Clearing while collapsed** | Not offered on the toggle. The filtered-empty state already carries **Clear filter** in the result area (unchanged), which is the case where a collapsed filter would otherwise trap the visitor; in every other case the bar is one tap away. |
| **No bar, no toggle** | Under «Навч. простори» with no listable locality the bar is empty, so the toggle is not rendered either. |

**Not added:** a sheet for the filters, a sticky toggle, a filter-count badge, a remembered open state
(`localStorage`), a desktop collapse.

### Per-feed epilogue, centred

The closing strip (*Supply-side entry*) stays one line of copy and one secondary key, last on the page —
but it now **speaks to the supply side of the feed on screen**, and is **centred** (text and key,
`text-align: center`): it is a closing line under a centred ring, not a left-aligned row of the list.

| Feed | Prompt | Key | Destination |
|---|---|---|---|
| **Викладачі** | `Directory.ForPractitioners.Prompt` — unchanged | `Directory.ForPractitioners.Action` — «Створити профіль» | `/account/sign-in?intent=teach` |
| **Навч. простори** | `Directory.ForSpaces.Prompt` — «Маєте навчальний простір? Каталог відкритий для нових просторів.» / *Run a learning space? The catalog is open to new spaces.* | `Directory.ForSpaces.Action` — «Відкрити простір» / *Open a space* | `/account/sign-in?intent=host` |

`intent=host` is the door's existing contract (#6673, [`../account/sign-in/spec.md`](../account/sign-in/spec.md) →
*Registration intent*: «Відкриємо ваш простір»); this page only emits it, exactly as it emits `teach`. Weight
is unchanged — a `.pd-key`, never a filled primary — and so is the reasoning: under either feed the page's
primary action is opening a row.

### Copy: «Навчальні простори», not «Студії»

Owner ruling 2026-10-01: the page's copy stops saying «студії». The feed, the page title, the empty and
error states and the meta read **«Навчальні простори»** / *learning spaces*.

| Key | uk | en |
|---|---|---|
| `Directory.Title` (sr-only `h1`, og/twitter title, and the «←» eyebrow on `/p/{slug}` and `/s/{slug}`) | Викладачі й навчальні простори | Instructors and learning spaces |
| `Directory.PageTitle` | Викладачі й навчальні простори — FlowOS | Instructors and learning spaces — FlowOS |
| `Directory.MetaDescription` | Викладачі й навчальні простори на FlowOS: знайдіть учителя за дисципліною або простір у своєму місті. | Instructors and learning spaces on FlowOS: find a teacher by discipline or a space in your city. |
| `Directory.Feed.Spaces` (ring cell) | Простори | Spaces |
| `Directory.Studios.Empty` | Жоден навчальний простір ще не відкрився для публічного перегляду. | No learning spaces have opened to the public yet. |
| `Directory.Studios.EmptyFiltered` | Немає навчальних просторів за цим фільтром. | No learning spaces match this filter. |
| `Directory.Studios.Error` | Не вдалося завантажити навчальні простори. | Could not load learning spaces just now. |

- **The ring cell reads «Навч. простори», not the full form.** `FlowRing`'s cell is a fixed 140px with a
  `nowrap` active label and no ellipsis (component-canon §6a); «Навчальні простори» at 600 14px measures
  140–163px across the system-sans fallbacks against a 124px content box. Same constraint, same answer
  as «Навч. плани» on the Стрічка ring (`me/feed/spec.md`, #6265): the abbreviation is a layout
  constraint of that one cell, not a second name — every other surface uses the full form.
  `Directory.Studios.Title` is deleted; the ring has its own key.
- **Copy only.** Resx **keys** (`Directory.Studios.*`), the `?feed=studios` URL value, CSS classes, the
  `/s/{slug}` route and every domain/code name keep «studio» — the precedent #6265 set for «план навчання».
  This spec keeps saying *Studios feed* where it describes the read; the visitor never reads that word.
- **Scope is this page.** Other public surfaces that say «студія» (landing, `/s/{slug}`) are not renamed here.

## Amenity filter — spaces feed (#7666, D48-A7, DEC-352)

The spaces feed («Навчальні простори») filters by what a place has. **Only this feed**: a practitioner has no
amenities, so the Викладачі feed carries no such control (a test pins the absence).

- **Control (density, owner 2026-10-15, #7746):** the **top-8** as toggle pills in the bar under the city picker,
  then a text key **«Усі зручності»** that opens a **sheet** with every system amenity in its five groups and a
  search line. The top-8 is **catalogue data** — `pinned: 1…8` on the entries of `config/catalogues/amenities.json`
  (Генератор · Укриття · Інтернет без світла · Без сходинок · Доступний туалет · Душ · Роздягальня · Килимки),
  never a list in code; the rest are in the sheet in group order. **A chosen condition that is not in the top-8
  stays in the bar** (after the eight): a selection never disappears because the sheet is closed.
  - **Pill:** a button with `aria-pressed`, **44px high as the hit area** (component-canon §1); the pressed one
    takes the tonal ground and a darker edge. Own amenities (D48-A4) are **not** here and are never searched.
  - **«Усі зручності»:** a take-coloured, normal-weight text key (§3), ≥44px, `aria-haspopup="dialog"`.
  - **Sheet:** `FlowSheet` (§4d) — closes by swipe-down, scrim and Escape; **no ×, no body «Закрити»**. Title
    «Усі зручності», a search line (`type="search"`, a line not a box), then the groups as the same pills.
    **Toggling inside it applies at once** (the URL changes, the list behind it reloads) and the sheet stays open.
  - **Search** matches the name (uk and en) and the catalogue's synonyms, case-insensitively, whichever the
    viewer's culture; groups with no match are hidden; none at all → «Нічого не знайдено» (`role="status"`).
    The query is not kept in the URL and is cleared when the sheet closes.
- **Semantics:** selected conditions combine through **«і»** — a place must have every one of them. The filter is
  applied **before** the visitor's window is cut (`IPublicStudioDirectoryClient.GetListableStudiosAsync`'s
  `amenityKeys` makes the read unpaged): applied after, a matching place past the first window would read as
  «none» and offer «Очистити» while it exists. `HasMore` is then exact — more matching places remain.
- **State in the URL:** `conditions=power.generator,comfort.shower` (system keys, comma-separated). A key the
  catalogue does not know is dropped on parse — the same rule as an unlisted city — so the page never narrows the
  list to nothing by a lever nobody can see. «Очистити» clears it with the city.
- **Collapsed bar (phone):** the summary names it as «Умови: N».
- **Empty:** the filtered-empty message and «Очистити фільтр» of the spaces feed apply to this filter too.
- **The bar exists** for the spaces feed whenever the catalogue has amenities, even with no listable locality
  (before this, no locality meant no bar to toggle).
- **Not here:** the desktop board W31-05's taxonomy panel is a later step.

## Location filter (#3888)

Sits **above** `.pd-filter` on narrow widths, **beside** it from desktop up (*Filter bar* above) — the
discipline filter narrows Practitioners only (see above) and is rendered only in the Викладачі feed (#6706); location narrows **both** feeds and is rendered in both, because
a practitioner has no location of its own and is found through the studio it collaborates with (see
*Domain grounding — location filter* below).

**Shape: a single-select chip row, no search field** — since #6716 an `OptionPicker` (*Canon audit* above); it was a bespoke `.pd-chip` before (no element colour
applies to a locality — it carries no Wu Xing signal). Rejected alternatives, and why:

- **Free-text / autocomplete** (the Photon/GeoSuggestion infra `src/Web/FlowOS.Web/Geo/*` already built
  for Studio Settings' address field, #3519/#3529) — that infra answers "what address did you mean",
  which is the wrong question for a visitor picking among a small, already-known set of cities where
  studios exist; reusing it would add an external API round trip and reopen the exact "typed a city with
  zero studios" dead end this filter exists to close.
- **Geolocation / nearest-N** — a real feature (permission UX, distance query) disproportionate to this
  task; the DoD asks only that a visitor can narrow by location, not that results are distance-ranked.

**The option list is the "no empty-result city" guarantee, not a defensive empty-state message.** The
chips are populated from `IPublicStudioDirectoryClient.GetListableLocalitiesAsync()` — distinct
`Tenant.AddressLocality` values among tenants that are already **listable** (the same de-facto-opt-in
rule the Studios section itself obeys, not merely `Status == Active`). A locality this method does not
offer can therefore never be a value a visitor selects, which is what makes "no listed studios for this
city" structurally impossible rather than something the empty state has to explain gracefully.
`AddressLocality` is owner-typed free text (Studio Settings), so values are grouped trimmed +
ordinal-ignore-case and the first-seen casing is what's shown.

No locality selected = **everything**, same landing-state rule as the discipline filter. **Since #6716 this is
an explicit leading «Усі» chip** (selected by default) rather than "click the selected chip again to clear";
picking a city and then «Усі» is how the filter is cleared from the control itself.

**Selected chip = `OptionPicker`'s own `.opt-chip--sel`** (fill + `--take` border + a check icon, §0a) — the
one selection language the component already defines for every choice field in the product, not a bespoke one
for this page.

## Domain grounding — location filter (#3888)

A practitioner carries no location field of its own — the only tie to a place is
`StudioCollaboration.TenantId` (a practitioner can collaborate with studios in more than one city). The
filter therefore resolves in two steps, both reusing the Studios section's own listability rule so
neither side of the catalog can offer or honour a locality the other would refuse:

1. `IPublicStudioDirectoryClient.GetListableTenantIdsAsync(locality, ct)` — which listable tenants sit
   in the chosen locality. Empty → short-circuit to zero practitioners without querying further.
2. `IStudioCollaborationRepository.GetActiveProfileIdsByTenantsAsync(tenantIds, ct)` — which profiles
   hold an **Active** collaboration with any of those tenants. Empty → same short-circuit.
3. The resulting profile-id allow-list is passed as `SearchPractitionersQuery.ProfileIdAllowList`,
   intersected in-memory alongside the existing discipline/element filters (same JSONB-translation
   limitation `SearchAsync` already works around for disciplines — see *Discrepancies / backlog*).

The Studios section applies the locality as a direct predicate instead:
`IPublicStudioDirectoryClient.GetListableStudiosAsync(take, ct, addressLocality)` narrows the
**candidate** window (`ITenantRepository.ListActiveAsync`'s own exact, case-insensitive match on
`AddressLocality`) before the existing listability filter runs — the #3610 candidate-window under-fill
caveat below therefore applies to a location-filtered Studios read too, just over a smaller candidate
set.

No aggregate, invariant, or domain-event changes — this is a read-model/query-shape change composed in
the Web layer, the same shape `GetListableStudiosAsync` (#3610) and Discover's teacher-fallback join
(#3966) already use. No new `ProjectReference` between the Practitioner and Platform modules: the Web
layer resolves tenant ids from one module and hands them to the other as a plain id list.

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
| **ready** | Result rows — each carrying its own avatar (*Row avatar* below) — in newest-irrelevant order = the repository's own order; each row links to `/p/{Slug}`. A window-honest result count precedes them as a **visually-hidden** screen-reader announcement only (`.pd-count.sr-only`, see *Result count* below; the visible line was retired by #5489). |
| **empty (no filter)** | "No practitioners have published a profile yet." No action offered — a visitor cannot fix this. |
| **empty (filtered)** | "No practitioners match this filter." + a **Clear filter** key, which is the one relevant next move. Distinct copy from the unfiltered case: the two are different facts about the world. |
| **error** | Inline message + **Try again** (re-runs the same query); the filter bar stays usable. |
| **background refresh** | Re-filtering swaps rows without a full skeleton flash: skeletons only on first load. |
| **unauthorized / forbidden / tenant** | N/A — the surface is anonymous and platform-scoped. Stating this is the point; a public page with a 403 branch is a page someone mis-scoped. |

## Result count (#4965, ~~visible~~ retired #5489)

> **RETIRED as a VISIBLE line (owner ruling, 2026-09-09, #5489).** «6 викладачів» above the list does
> not earn its place at the top of the page — that is the whole reason, and it is sufficient. Nothing
> below was found wrong: #4965's window-honest reasoning is intact and is why the **announcement**
> survives. The count is no longer rendered as visible text; it remains as a **visually-hidden
> `aria-live` region** (`.sr-only`), because the two audiences are not in the same position — a sighted
> visitor sees the rows change under a filter, while for a screen-reader user that change is otherwise
> **silent**. Deleting the element outright would have been an accessibility regression wearing the
> costume of a tidy-up. `Directory.Count.*` / `Directory.CountAtLeast.*` and the plural helper stay in
> use, unchanged.
>
> A visible total is not what returns if this is revisited: `SearchPractitionersAsync` reads
> `pageSize+1` and has no total-count query, so any exact "N results" figure needs that query first.

**Decision: window-honest, not a total.** `SearchPractitionersAsync` deliberately reads `pageSize+1`
to answer "is there more?" without a total-count read (*Domain grounding* above) — adding one to
state an exact "N results" figure would be the total-count read the page's own comment already
disclaims. So the ready state states what it actually knows:

- **The window holds everything** (`_hasMore == false`): the exact count of the loaded rows —
  `Directory.Count.*` — because at that point the loaded count *is* the true total for the active
  filter, not a guess.
- **The window is overfull** (`_hasMore == true`): `Directory.CountAtLeast.*`, an explicit "N+"
  (e.g. "24+ practitioners") — a lower bound, stated as one, never rounded up into a false total.

Rendered in the **Practitioners** section only, as a **visually-hidden** (`.sr-only`) `aria-live="polite"`
region ahead of the result rows — ~~one visible line above the result rows~~ (#5489, above) — so a
re-filter's new count is announced the same way the row swap already is (*Required states* →
background refresh). Plural-correct for both locales via the shared Slavic
three-form helper (`ProfileMetaFormatter.Plural`, already used by the Profile hero and Discover's
`PractitionerDetail`) rather than a second copy of the one/few/many rule.

**The Studios section deliberately does NOT get this treatment.** Its own `HasMore`
(`GetListableStudiosAsync`) answers a different question than the Practitioners one: it compares the
**candidate** tenant total against the take, not the listable-result count (*Domain grounding —
studios* above), and the *Discrepancies / backlog* candidate-window under-fill note records that a
window can return **zero** listable rows while `HasMore` is still `true`. A "N+" line built on that
signal would assert a lower bound the data does not support — the same dishonesty this task exists to
avoid, just on the other section. Fixing that needs the denormalized listable-tenant read the backlog
note already names, not a copy-only change; until then the Studios section states no count at all.

## Studios section (#3610)

Since #6706 this is the **«Студії» feed** of the ring (*Two feeds, one ring*), not a section below the
practitioner rows: no heading of its own (the ring cell, `Directory.Feed.Spaces`, names it), no new route and no
new nav-dock decision (this page's own archetype: an anonymous public discovery list, `page-canon.md` §8).
Each feed owns its own loading/ready/empty/error state independently. The row shapes and states below are
unchanged.

| State | Behaviour |
|---|---|
| **initial loading** | Row skeletons at final row height, own heading already visible above them. |
| **ready** | Studio rows: name + `AddressLocality` (when present), each linking to **`/s/{Slug}`** — the studio's front door, not its schedule (see *Where a studio row lands* below). Repository order (by name) — no relevance ranking exists to prefer. |
| **empty (no filter)** | "No studios have opened to the public yet." No action offered. |
| **empty (location filtered)** | "No studios match this filter." + the same **Clear filter** key Practitioners uses (#3888 — before the location filter, this section had exactly one empty state; it now has the same filtered/unfiltered split Practitioners already had). |
| **error** | Inline message + **Try again**, independent of the Practitioners section's own error state. |
| **unauthorized / forbidden / tenant** | N/A — anonymous, and the read spans candidate tenants rather than being scoped to one. |

### Where a studio row lands (#3720)

The row points at **`/s/{Slug}`**. It pointed at `/s/{Slug}/classes` because, when this section was
written, the bare route did not exist — `s/[Slug]/spec.md` says so in its own Purpose («until #3629
the route did not exist, so that link had to point at `/s/{slug}/classes`») and lists this directory
as shipping *"after this page so that directory results have somewhere to land"*. #3629 shipped the
front door; the row was never repointed, so all 12 listed studios still landed inside a schedule.

The front door is the correct target for the same reason the row exists: a directory answers *which
studio*, and the studio's own page answers *what it is, where it is, who teaches, and when* — the
schedule is one of those four, and it is one tap further on. A row that skips it also skips the only
route to the studio's published content pages, which is precisely why some studios are listable at all.

Row shape deliberately carries **no discipline/element tags** — a studio is not tagged with a single
practice the way a practitioner profile is, and the listability read has no taxonomy join. Showing
`AddressLocality` (already public via `/s/{Slug}/classes`) gives the row *something* besides a bare
name; a studio with no locality set shows only its name, same degrade-gracefully rule the practitioner
row's "no disciplines" case already follows.

### Studio row avatar (#5490)

Each studio row carries a **36px `FlowAvatar`**, the same identity mark the practitioner row above
carries — a studio row rendering no mark at all, next to a practitioner row that does, is a gap, not a
ratified asymmetry (measured on staging 2026-09-09: 0 of 3 studio rows carried any `<svg>`/`<img>`).

**Squircle, not circle (component-canon §6).** `ProfileEventRow`'s `Focus=Studio` already draws this
exact distinction — squircle reads as *place*, circle as *person* — and this row reuses it rather than
inventing a second shape rule: `border-radius: 33%` on the avatar's wrapper (`.pd-row-av--sq`), the same
value `ProfileEventRow.razor.css`'s `.per-av--sq` uses.

**Fallback: the generated initial, never an empty box (`FirstLetter`, same rule as the practitioner
row above).** A studio with no logo is the common case on a young platform, so this is not an edge case
— `FlowAvatar`'s `FirstLetter` is the studio name's first letter, uppercased, identical in shape to the
practitioner row's own initial fallback. `ImageSrc` is set only when `LogoRef` is present.

**Resolved off the tenant row already read here, not batched separately.** Unlike the practitioner
avatar (a person-level fact resolved through `IPersonAvatarClient`, a second round trip), `LogoRef`
lives on `Tenant` itself — `StudioDirectoryListItemDto` carries it straight from the same
`ListActiveAsync`/listability read `GetListableStudiosAsync` already performs, so there is no additional
call to batch: the projection is free. `StudioPublicHomeClient.cs` and `PublicScheduleClient.cs`
already project `Tenant.LogoRef` the same way, for the same reason.

**No discipline aura**, matching the practitioner row's own choice immediately above and for the same
reason — a studio has no single discipline to derive a hue from in the first place.

## Supply-side entry (#4966)

**Decision: yes, one affordance, and it is the last thing on the page.** The alternative — leave the
page purely demand-side and put practitioner acquisition somewhere else — was rejected on a
measurement: on production 2026-09-02 the catalog listed **3** practitioner profiles, **2** of them
service accounts. A catalog is the evidence a teacher uses to judge whether the platform is real, and
this one is thin precisely because supply has no funnel. Sending them away to find one elsewhere
assumes they will look.

**Since #5423 the catalog no longer lists service accounts at all**, which sharpens that measurement
rather than retiring it: of the 3 profiles counted on 2026-09-02, the 2 internal ones are now excluded
by `IInternalActorDirectory` (see `docs/architecture/authorization-model.md` → *Internal accounts*), so
the catalog a visiting teacher judges the platform by is thinner still. The argument for a supply-side
affordance is the stronger for it — the rows that remain are all real people.

**Shape.** A single closing strip after the active feed: one line of copy and one secondary key, centred, speaking to that feed's supply side since #6720 (*Per-feed epilogue, centred* above). Not a
banner, not a sticky CTA, not a card, and not a new route.

| Property | Value |
|---|---|
| Position | last child of `.pd-shell`, after the active feed |
| Destination | `/account/sign-in?intent=teach` under Викладачі, `…&intent=host` under Навч. простори (#6720; `intent` added #6675; `source` dropped #6673) |
| Weight | secondary key (`.pd-key`), never a filled primary |
| Copy keys | `Directory.ForPractitioners.Prompt`, `Directory.ForPractitioners.Action`; `Directory.ForSpaces.Prompt`, `Directory.ForSpaces.Action` (#6720) |

**Why last, and why not sticky.** The page's primary action is opening a practitioner or studio row —
that is the Purpose, verbatim, and a visitor looking for a teacher must not be pushed toward
registering as one. Two consequences follow and both are placement rules, not preferences:

- *Hierarchy / reading flow.* A teacher forms their judgment BY reading the catalog. The invitation
  is only persuasive after they have seen it, so the end of the scroll is where it is both least
  intrusive and most convincing. A visitor who came for a teacher has already reached a row by then.
- *No sticky CTA.* A sticky supply key would compete with the primary action on every screen of the
  scroll, on the one page whose stated job is the opposite. The end-of-scroll position also lands in
  the thumb zone at 390px without pinning anything.

**It renders in every result state, including both empty ones.** The empty-unfiltered state says "No
practitioners have published a profile yet" and offers the visitor nothing, by design — *a visitor*
cannot fix it. A practitioner can, and that is exactly the state in which this affordance is most
relevant. The strip sits outside both sections so it does not need a branch per state.

> **Superseded by #6673.** The marker below is gone from the link. Nothing ever read it: the door did not bind
> it, and no analytics tag was ever configured on it. The funnel is now measured by `intent=teach`, which
> `signup_complete` carries as an event parameter. The passage is kept as the record of why the link targets
> `/account/sign-in` directly, a reason that still holds for `intent`.

**The source marker was `source=practitioner-directory`, and it is recorded here rather than only in
the markup** so the funnel stays measurable if the markup moves. Two facts about it, both measured
2026-09-02:

- There is **no prior source-marker convention** in `src/Web` — `SupplyParameterFromQuery` is used for
  `email`/`fullname`/`phone`/`invite`/`studio`, and a grep for `source|src|from|ref` returns nothing
  (controlled against `invite`, which the same pattern finds). This marker establishes the shape; a
  second funnel should follow it rather than invent a parallel one.
- The link points at `/account/sign-in`, **not** at `/account/register`, on purpose.
  `RegisterPage` is a redirect that forwards a fixed allow-list of query parameters
  (`error`, `email`, `fullname`, `phone`, `invite`) and then `NavigateTo(..., replace: true)` — an
  unknown `source` would be **silently dropped before analytics ever saw it**, and the funnel would
  read as zero rather than as broken. `SignInPage` does not bind `source` either, but it is the final
  URL, so the marker survives in the address bar where a page-view records it.

**The strongest case AGAINST this change, stated rather than left to be discovered.** A route to
registration already reaches this page: `LandingLayout` renders «Почати» as
`<a class="lp-btn lp-btn-primary" href="/account/sign-in">` in the public header, on
every public page including this one (`LandingLayout.razor:39`, measured 2026-09-02). So #4966's
phrasing — *"no route to creating a profile"* — is **not accurate**, and anyone re-reading this
decision should know that before weighing it.

The gap is narrower than the issue states, and it is still real:

- **The header CTA says nothing about who it is for.** «Почати» on a catalog of teachers is
  audience-less — start as a student, as a studio, as a teacher? The issue's other phrase is the
  accurate one: there is *no statement that the catalog is open*. The strip states it.
- **The header link carries no source marker**, so a registration arriving through it is
  indistinguishable from one arriving from the landing page. The funnel this task exists to make
  measurable cannot be measured through that link, and adding a marker to a layout-level CTA shared
  by every public page would measure "public header", not "practitioner directory".
- **Position relative to the evidence.** The header is above the catalog and top-right — the hardest
  corner to reach on a phone, and seen *before* the visitor has any reason to be persuaded. The
  strip is after the catalog, which is the evidence a teacher actually judges on.

That the header CTA is itself a filled primary is a `LandingLayout` decision and out of scope here;
it is the reason this strip is a `.pd-key` and not a second filled button on the same screen.

**Not adopted here**, so a later reader does not re-litigate them: a "for teachers" landing route, a
benefits list, a practitioner count, a top-of-page banner, and a modal. Each is a marketing surface
rather than a catalog affordance, and the task's own scope is one route-level entry point.

## Paging

`pageSize` 24 for **both** feeds independently, each with its own **Show more** key that grows that
section's window to the next 24. Same "grow the window, no offset page" shape for Practitioners
(above). The Studios section's `GetListableStudiosAsync` pages the **candidate** tenant window, not the
listable result — see *Discrepancies / backlog* for why this can under-fill a page.

**The window is also a fixed-height scroller (#6824, [`component-canon.md` §6e](../../component-canon.md)).** Each feed's rows sit in a region capped at `min(24rem, 60vh)` with its own scroll, so a longer list never makes the page longer. **Show more** is the last child of that region and appends the next 24 rows inside it; the window keeps its scroll position. The region is focusable (`tabindex="0"`, `role="region"`, `aria-label` = the feed name). The two feeds are independent windows, as before; the empty, error and loading states render inside the same region so the page height does not jump between them.

There is no total-count read for either section (*Domain grounding* above), so neither section's count
— where one exists — states a total. The Practitioners section states a window-honest count instead
(*Result count* above, #4965); the Studios section states none, for the reason recorded there.

## Responsive

Single column throughout; rows are full-bleed within a `max-width: 640px` shell, matching
`s/{Slug}/classes`. Filter chips wrap. Touch targets ≥ 44px on chips and rows (the whole row is the
link, not just the name). Body ≥ 16px. No hover-only affordance — the row's link is the row.

## Localisation

All copy via `IStringLocalizer<PublicResource>` (`Directory.*` keys for Practitioners, `Directory.Studios.*`
for the Studios section, #3610, `Directory.ForPractitioners.*` for the supply-side strip, #4966), en + uk. Discipline **names** come from the taxonomy's `NameUk` when
the culture is uk (`DisciplineDisplayName`), not from resx — the taxonomy owns them. The Studios section
has no discipline names to resolve, so it carries no taxonomy dependency of its own. Locality **values**
(the chip labels) are owner-typed data (`Tenant.AddressLocality`), not resx — only the `Directory.FilterByLocation`
group label and the reused `Directory.ClearFilter`/`Directory.Studios.EmptyFiltered` keys are localised (#3888).

**The locale switcher is not added here.** #3600 (in flight, PR #3608) moves `FlowLanguageSwitcher`
into `LandingLayout` for every public page; adding a second one on this page would collide with it and
then double-render. If #3600 lands first this page inherits it for free, which is the correct
dependency direction.

## SEO

`<PageTitle>` + meta description + `og:title`/`og:description`/`og:url`/`og:type=website` +
`twitter:card=summary`/`twitter:title`/`twitter:description` + `<link rel="canonical"
href="{BaseUri}practitioners">` — canonical is **unfiltered**, so the 37 filter permutations do not
present themselves as 37 pages of near-identical content. The og/twitter set was added by #3757: this
was the one public-surface page with no sharing tags at all, so a link to `/practitioners` shared on any
social platform degraded to whatever the platform's own scraper guessed from `<title>`/description. No
`og:image` — the catalog has no single representative image (#3757 tracks the platform-wide `og:image`
gap separately, pending #3662). `JsonLdSchemas` carries no `ItemList` today; emitting one for the result
set belongs to the epic's own SEO sweep (#3606) rather than being invented here in a second place. The
**sitemap entry for this route now exists** (#3726) — `/practitioners` is advertised as a static entry;
which routes are advertised is ratified in `page-canon.md` §6, not per page, because it is a property of
the surface.

## Discrepancies / backlog

- **Studios: candidate-window paging can under-fill a page (#3610).** `GetListableStudiosAsync` pages
  Active *candidate* tenants (24 at a time) then filters to listable ones — if most Active tenants have
  neither a published page nor a bookable class, a page of 24 candidates can yield very few or zero
  listable rows even though more exist further in the candidate set. Fine at current studio counts; the
  fix (if it becomes visible) is a denormalized listable-tenant read updated by the outbox
  (`ContentPagePublished`/`ContentPageUnpublished`/`BookingOpened`/`ClassCancelled`), not a bigger page.
- **Studios: "bookable" reads concrete `ScheduleSlot` rows only (#3610).** The 90-day window counts slots, so a studio is listable only for classes already created (a recurring series is created as slots, DEC-168).
- **Name search exists since #6675 — for practitioners only, in memory.** `NameContains` filters after
  `SearchAsync` has materialised the active profiles (like the discipline filter), so it costs no
  index today and inherits the materialise-everything limit below. The Studios section has no name
  predicate (`ITenantRepository.ListActiveAsync`); a studio the visitor knows by name is found by city.
- **`SearchAsync` materialises every active profile** before filtering and paging — JSONB discipline
  columns are not translatable to SQL. Fine at present scale, and the first thing to fix when the
  directory is genuinely large. Not introduced by this page; recorded because this page is what makes
  it a *public* hot path for the first time.
- **`.disc-tag--<element>` is dead markup in the shipped app**: `FindSpacePage.razor:62` renders it,
  no stylesheet anywhere defines it (its own `FindSpacePage.razor.css` has 0 occurrences against 4 for
  `.fsp-tile`), so those discipline tags ship with no element colour at all while the mockup shows
  them coloured. Separate bug, filed against `/practitioner/find-space`, not fixed here.
- **No trial-offer mark on this page's cards (#4903, owner ruling 2026-09-01).** #4903 makes a
  tenant's `TenantTrialPolicy` visible on the storefront (`s/[Slug]/spec.md`), the class card
  (`classes/spec.md`), and the practitioner's own session rows (`p/[slug]/spec.md`) — deliberately
  **not** here. A practitioner card has no single `TenantId` — `PractitionerSearchResultReadModel`
  is platform-scoped and a practitioner can hold Active collaborations with several studios whose
  policies can disagree on mode (`Free` at one, `Discounted` at another, or one and not the other) —
  so there is no honest way to render the issue's exact wording («перше заняття безкоштовне» /
  «перше заняття зі знижкою») on a directory row without either picking one studio arbitrarily or
  collapsing to a weaker, mode-less "some studio offers something" claim the issue never asked for.
  The three surfaces above already carry the signal once a visitor opens a specific studio or
  session, at the point where it has a single tenant and can be stated precisely — adding a second,
  necessarily vaguer place to state the same fact here was rejected rather than invented.
- The `/practitioners` **route** and the `/practitioners/*` **JSON endpoints** share a prefix without
  colliding (different path templates). Worth knowing before anyone adds a `GET /practitioners` root
  endpoint, which *would* collide with this page.

## «Шукаю» (D52-X63y (2), board `PractitionersPhoneSeek`)

While `Release.Relationships.Seek` is on, the list ends with «Не знайшли потрібного? Залишити запит ›» (→ `/шукаю`), and an empty result offers the request in place of the empty words; with a filter set, «Очистити фільтр» stays under it. Flag off: the page is as before.
