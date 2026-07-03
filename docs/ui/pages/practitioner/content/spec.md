# Practitioner Content Hub — list (`/practitioner/content`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/content` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/ContentHub/PractitionerContentHubPage.razor` |
| **Layout** | `PractitionerGateLayout` (folder default) |
| **Auth** | auth (gate) — `[Authorize]`, practitioner-and-above (self-presentation is a role capability, page-canon §7) |
| **Archetype** | Tenant-Desktop — canon "web master-detail" (list master + editor detail). Not Admin master/inspector, not a feed. See [`../../archetypes.md`](../../../archetypes.md). |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | `docs/ui/brand-assets/pages/content-hub.html` (page-canon §7) |
| **Status** | spec-done |

## Purpose

The practitioner's own list of portable content pages (`/p/{ActorSlug}/pages/{PageSlug}`), reached via the gear → «Контент-хаб». It is a **thin index**: pick a page and go straight into its block editor. It is a composition surface, **not a feed** and **not an admin console** — the canon (page-canon §7) is a quiet, flat, divided list, not a master/inspector with lifecycle buttons.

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

- **#1867 / #1945 — current implementation deviates from canon.** `PractitionerContentHubPage.razor` (#1867) is built as an **admin master/inspector**, not the canon flat list:
  - Uses `FlowAppView` with a `Toolbar` (title + **pill status-filter group** `Усі/Чернетки/Опубліковані/Архів` + a **prominent "New page" `FlowButton`** with `add` icon).
  - `Master` renders rows as **`FlowCard`-boxed items inside a `flow-panel`** (`ch-card-list`) — card borders + panel box, not hairline-divided flat rows.
  - A separate **`Inspector` panel** shows a `flow-detail-list` summary plus standalone **Publish / Unpublish / Archive / Edit** `FlowButton`s — exactly the summary+action layer the canon removes.
  - Selecting a row opens the Inspector (query `?id=`) rather than navigating into the block editor.
  These must be realigned to the flat divided list + master-detail (list→editor) in a **follow-up implementation task** (this pass reworks spec + mockup only).
- **`Admin/Content/ContentHubPage.razor` likely shares the same deviation** (admin master/inspector pattern). Needs a **separate audit** to confirm and, if so, its own realignment task — the admin Content Hub may legitimately keep a heavier admin archetype, so do not assume the practitioner canon applies unchanged; decide per surface. **(Under collective decision — raised in TG with pros/cons.)**
- Status badge text in the current code renders the **raw C# status string** (`@item.Status` / `flow-status-badge-{status}`) — not localized. Target canon shows localized «Чернетка / Опубліковано / Архів». Fix during realignment.
- **Pagination → resolved (owner): finite scroll.** Replace the 20/page numbered prev/next with **bounded scroll / load-more** (better on mobile) — but **never infinite**: the list has a clear end, marked by a quiet «кінець списку» terminus once everything is loaded. Realign the code to this during implementation.
- **«Actor unresolved» → resolved (owner): keep** the in-page soft "complete your profile" state (not the shell `/error/403`) for this facet.

Cross-links: FlowOS #1945 (this rework), #1867 (rebuild/realignment target).
