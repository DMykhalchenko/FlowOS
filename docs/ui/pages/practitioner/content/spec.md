# Practitioner Content Hub — list (`/practitioner/content`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/content` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Practitioner/ContentHub/PractitionerContentHubPage.razor` |
| **Layout** | `PractitionerGateLayout` (folder default) |
| **Auth** | auth (gate) — `[Authorize]`, practitioner-and-above (self-presentation is a role capability, page-canon §7) |
| **Archetype** | **Redirect** (since #6954) — the catalogue moved into the settings tree; this route is a redirect-only shell. |
| **Board** | `canvas/ContentPage.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §7) |
| **Status** | redirect — folded into settings (#6954) |

> **Folded into the settings tree (#6954, epic #6941).** The teacher's own page catalogue is now **Викладач →
> Сторінки** (`/settings?active=pages`, `ContentPagesSettingsBody`), per the epic principle that a catalogue of
> what a role offers lives in settings. `/practitioner/content` survives only as a redirect into it
> (`SettingsTree.Pages`), carrying existing links and bookmarks; it is declared in
> `FoldedRoutes`. The **editor** routes (`/practitioner/content/new`, `/practitioner/content/{id}`) are
> unchanged — a create/edit surface is a form, not folded (page-canon §6). The list behaviour below is retained
> as the specification of what the settings catalogue renders.

> **The list as built (#13441, boards `PractitionerPages` / `DeskPractitionerPages`, which win over the component notes below):** eyebrow «<name> · викладання» on the phone; the key «Нова сторінка» first;
> rows with the title, the public address of a published page or «ще не опублікована», the status and the day; a note under the list about the «Сторінки» tile; a 760px column from 1024px.

## Purpose

The practitioner's own list of portable content pages (`/p/{ActorSlug}/pages/{PageSlug}`). It is a **thin index**: pick a page and go straight into its block editor. It is a composition surface, **not a feed** and **not an admin console** — the canon (page-canon §7) is a quiet, flat, divided list, not a master/inspector with lifecycle buttons.

> **How it is reached: the «Сторінки» feed cell, wearing the Teacher facet (FlowOS#5013).** Nothing
> reached it before that. This spec said "reached via the gear → «Контент-хаб»" from the day it was written, and that entry point was removed by the ratified #2132
> settings-ring redesign — `SettingsPage.razor`'s ring comment ends "(Контент-хаб removed.)", and
> page-canon §5a states the rule: *«Контент-хаб is removed from settings — it's a content destination
> (its own feed-pattern page), not a setting.»* Nothing replaced it. `grep -rn '/practitioner/content'`
> over `src/Web` matches only the three ContentHub pages themselves, so a practitioner can hold a
> populated, publicly-live page and have no in-product way to open it.
>
> The routes work when typed. A settings-ring entry is the one resolution §5a already rules out.
>
> **RESOLVED (#5013): the existing «Сторінки» feed cell is the entry point, and its SUBJECT is the
> ACTIVE FACET.** Wearing **Host** the cell lists the studio's tenant `ContentPage`s — today's
> behaviour, unchanged. Wearing **Teacher** it lists the actor's own `PlatformContentPage`s, i.e. this
> hub. Both rows lead to the same block editor; only the owner of the page set differs. This is an
> extension of §6 and of the #2311/#2315 orphan-resolution table, not a new pattern: «Сторінки» already
> exists, already routes to an editor form rather than the CreateMenu, and already carries
> `AllowsCreate: false` for that reason.
>
> **Why the facet rule cannot orphan anyone — measured, not assumed.** The open question was whether an
> independent practitioner holds the Host facet; if they held only Teacher, a facet-keyed cell would
> hide their *tenant* pages and reproduce this very bug mirrored. It cannot: `Host` is granted in
> exactly one place, `AccountEndpoints.cs:394`, immediately after a tenant is provisioned — *"Provisioning
> a studio is choosing to be its host (#2777)… Both doors into the Host facet come through here"*. So
> **Host ⟺ has a tenant**, an independent practitioner has no tenant and therefore no tenant pages to
> orphan, and a person holding both facets reaches either set by switching the one they wear.
>
> The cell's binding guard was `tenantId.HasValue`, which is why a dependent teacher and an independent
> practitioner got no cell at all; #5013 replaced it with one case per facet (`actualFacet == Host &&
> tenantId.HasValue` / `actualFacet == Teacher`), each naming its own facet rather than "not the other
> one".

## Component inventory

Canon vocabulary (from [`../../component-canon.md`](../../../component-canon.md)): **Header** · **Feed** (as a plain divided list, not projection cards) · **Editor/Form** (the detail target, a separate route). No **Plate**, no toolbar of pill filters, no Inspector panel.

Concrete pieces this page composes:

- **List header** — page title «Контент-хаб» + muted sub-line (`ваші сторінки · /p/{slug}`). No prominent action button.
- **Flat divided rows** — one per page; hairline `--line` divider between rows; **no card border, no `flow-panel` box**.
- **Status pill** — inline `dot + text` (coloured dot + «Чернетка» / «Опубліковано» / «Архів»). State is conveyed by **text**, never colour alone (a11y). Colours only from the sanctioned palette: published `--take`, draft `--sumi-3/4`, archived `--sumi-4` at reduced opacity.
- **Create affordance** — «+ Створити сторінку», a **quiet inline link** (`--take`, link-style) placed **under the list**, not a toolbar button.

### Row anatomy

```
[ Title (serif-adjacent, --sumi)          · status pill (dot+text) · › ]
[ /p/{slug}/pages/{page-slug}  (muted --sumi-3, --num) ]
```

`Title` + `muted URL` stack on the left (flex:1, truncated); the **status pill** and a **chevron** sit at the right edge. The whole row is one click target → navigates to the editor. There are **no per-row action buttons** (no Edit/Publish/Archive ghost buttons on the row).

## Master-detail behaviour

- **Desktop (wide):** **navigate-away** (owner decision #1959 Q3 = A) — the list fills the frame and a row-click **navigates** to the editor route (`/practitioner/content/{Id}`), exactly as on mobile. There is **no** embedded side-by-side detail pane; a true two-pane master-detail would require the block editor to be refactored into an embeddable component (a deferred follow-up), so it is out of scope here.
- **Mobile (narrow):** single pane. The list fills the screen; tapping a row **navigates** to the editor route (`/practitioner/content/{Id}`), which replaces the list. Back returns to the list. No side-by-side, no inspector sheet.
- **Selection navigates straight into the editor** — there is no intermediate summary/inspector panel and no standalone Publish/Unpublish/Archive controls on the list. The whole page lifecycle (Чернетка → Опубліковано → Архів, slug change, live-edit notice) lives **inside** the editor's contextual dock, not on this list.

### Detail target — the block editor (already canon; not redesigned here)

`EditPlatformContentPage.razor` (`/practitioner/content/{Id}`) is the detail target and **already matches canon**: back + eyebrow «Контент-хаб», status pill, slug row (change = URL-change warning), ordered blocks (Заголовок · Текст · Кнопка · Вбудова · Зображення · Галерея) + «Додати блок» bottom-sheet, and the contextual dock (Закрити · Guide · Зберегти/Опублікувати). This spec references it as the navigation target and **does not restyle it**. The «+ Створити сторінку» link routes to the create flow (`/practitioner/content/new`), which lands in the same editor shape.

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` — see [`../../page-canon.md`](../../../page-canon.md) §8.

| State | Handling (target canon) |
|---|---|
| `loading` | In-list hairline skeleton rows (title + sub placeholders) under the header — no separate `flow-panel`, no spinner. |
| `empty` | Quiet in-list message («Ще немає сторінок…») centred, with the same «+ Створити сторінку» inline link. No boxed state panel. |
| `ready` | The flat divided list of rows. |
| `error` | Inline `role="status"` message above the list (localized domain-error text); the list stays rendered. |
| `permission-denied` (actor unresolved) | Soft in-page state «Complete your profile first» — a gentle prompt, not a shell 403. (Divergence flagged below; keep as a deliberate soft state or reconcile with the facet's 403 convention.) |

## Accessibility

- Each row is a single, keyboard-focusable link/button (whole-row target); chevron is decorative (`aria-hidden`).
- Status is `dot + text`: never rely on the dot colour alone. Pills read as real text to screen readers.
- The list is a `list` / `listitem` structure with an `aria-label` («ваші сторінки»); the page has an `sr-only` H1 region title.
- The create link is a normal focusable link with visible text; not an icon-only control.
- Mobile row min tap target ≥ 44px (row padding satisfies this); body/label sizes respect the washi ramp (mobile body ≥ 16px where inputs focus — n/a here, no inputs).
- Selected-row state (desktop) is not conveyed by the `--sel` wash alone — it also drives which page the editor pane shows and should carry `aria-current`.

## Discrepancies / backlog

**None open.** The whole section that stood here described the pre-realignment page and is stale in every bullet — the realignment shipped and the live page now *is* the canon flat list. Retracted in the canon-rot sweep (#2449), with the code that disproves each claim:

- ~~**#1867 / #1945 — implementation deviates from canon** (`FlowAppView` + `Toolbar` + status-filter pills + `FlowCard`-boxed rows in a `flow-panel` + a lifecycle-button `Inspector`).~~ **RESOLVED** — `PractitionerContentHubPage.razor:17-20,62-80` is a flat `<ul class="ch-rows">` of hairline rows, each a whole-row `<a>` straight into `/practitioner/content/{Id}`. No `FlowAppView`, no toolbar, no pills, no `FlowCard`, no Inspector; the page's own header comment states the realignment.
- ~~**`Admin/Content/ContentHubPage.razor` likely shares the same deviation** — needs a separate audit.~~ **OVERTAKEN** — the admin hub was realigned to the same flat-canon list (`Admin/Content/ContentHubPage.razor:19`, its own header comment says so, canon at `../../admin/content/spec.md`). The audit this bullet asked for has no subject left.
- ~~**Status badge renders the raw C# status string** (`@item.Status`), not localized.~~ **RESOLVED** — `StatusOf()` (`PractitionerContentHubPage.razor:141-146`) maps `Published`/`Archived`/default to the localized «Опубліковано» / «Архів» / «Чернетка» labels, rendered as a dot + text pill (`:73-74`).
- ~~**Pagination — replace the 20/page numbered prev/next with finite scroll.**~~ **RESOLVED** — `:82-93` implements load-more (`ch-more-link` → `LoadMoreAsync`) with a quiet «кінець списку» terminus (`ch-end`) once `_hasMore` is false. No numbered pager remains.
- ~~**«Actor unresolved» → keep the in-page soft "complete your profile" state.**~~ **RESOLVED** — `:28-34` renders exactly that: `ContentListState.ProfileIncomplete` → a soft `role="status"` block + a link to `/practitioner/profile`, not a shell 403.

Cross-links: FlowOS #1945 (spec/mockup rework), #1867 (the realignment, now landed).
