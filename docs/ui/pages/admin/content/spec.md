# Admin Content Hub — list (`/admin/content`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/content` (list) · `/admin/content/new` + `/admin/content/{Id:guid}` (editor) |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Content/ContentHubPage.razor` |
| **Layout** | `AdminDisciplineGateLayout` (folder default) |
| **Auth** | auth (gate) — `[Authorize]`, studio staff/admin; tenant resolved server-side from the authenticated user |
| **Archetype** | Tenant-Desktop — canon "web master-detail" (list master + editor detail). **Not** Admin master/inspector, **not** a feed. See [`../../../archetypes.md`](../../../archetypes.md) and [`../../page-canon.md`](../../../page-canon.md) §7. |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | `docs/ui/brand-assets/pages/content-hub.html` (page-canon §7) · TRC-CONTENT-HUB-001 |
| **Status** | spec-done |

## Purpose

The studio's list of its tenant-scoped content pages — `about`, `pricing`, `FAQ`, and
custom pages — that render on the tenant's public site (`/pages/{tenantSlug}/{slug}`),
reached via the admin nav → «Контент-хаб». It is a **thin index**: pick a page and go
straight into its block editor. It is a composition surface, **not a feed** and **not
an admin console** — under owner decision (#1959, Q3 = **A**) the admin Content Hub list
is aligned to the **same flat-list canon** as the practitioner list (#1945), **not**
kept as an admin master/inspector with lifecycle buttons. Canon (page-canon §7) is a
quiet, flat, divided list.

The page is **single-tenant**: it shows the pages of the studio the signed-in staff
member belongs to (tenant resolved server-side), not a cross-tenant platform view. So
there is **no owner/tenant column** — every row belongs to the same studio. (See
[Discrepancies](#discrepancies--backlog) for the platform-super-admin open question.)

## Component inventory

Canon vocabulary (from [`../../component-canon.md`](../../../component-canon.md)):
**Header** · **Feed** (as a plain divided list, not projection cards) · **Editor/Form**
(the detail target, a separate route). No **Plate**, no toolbar of pill filters, no
Inspector panel.

Concrete pieces this page composes:

- **List header** — page title «Контент-хаб» + muted sub-line (`сторінки студії · /pages/{tenantSlug}`).
  No prominent action button.
- **Flat divided rows** — one per page; hairline `--line` divider between rows; **no
  card border, no `flow-panel` box**.
- **Status pill** — inline `dot + text` (coloured dot + localized «Чернетка» /
  «Опубліковано» / «Архів»). State is conveyed by **text**, never colour alone (a11y).
  Colours only from the sanctioned palette: published `--take`, draft `--sumi-3/4`,
  archived `--sumi-4` at reduced opacity.
- **Create affordance** — «+ Створити сторінку», a **quiet inline link** (`--take`,
  link-style) placed **under the list**, not a toolbar button.

### Row anatomy

```
[ Title (serif-adjacent, --sumi)          · status pill (dot+text) · › ]
[ /pages/{tenantSlug}/{slug}  (muted --sumi-3, --num) ]
```

`Title` + `muted URL` stack on the left (flex:1, truncated); the **status pill** and a
**chevron** sit at the right edge. The whole row is one click target → navigates to the
editor. There are **no per-row action buttons** (no Edit/Publish/Archive ghost buttons
on the row).

## Master-detail behaviour

- **Desktop (wide):** **navigate-away** (owner decision #1959 Q3 = A) — the list fills the
  frame and a row-click **navigates** to the editor route (`/admin/content/{Id}`), exactly
  as on mobile. There is **no** embedded side-by-side detail pane; a true two-pane master-
  detail would require the block editor to be refactored into an embeddable component (a
  deferred follow-up), so it is out of scope here.
- **Mobile (narrow):** single pane. The list fills the screen; tapping a row
  **navigates** to the editor route (`/admin/content/{Id}`), which replaces the list.
  Back returns to the list. No side-by-side, no inspector sheet.
- **Selection navigates straight into the editor** — there is no intermediate
  summary/inspector panel and no standalone Publish/Unpublish/Archive controls on the
  list. The whole page lifecycle (Чернетка → Опубліковано → Архів, slug change,
  edit-live notice) lives **inside** the editor's contextual dock, not on this list.

### Detail target — the block editor (already canon; not redesigned here)

The content-page editor (`/admin/content/{Id}`, `/admin/content/new`) is the detail
target and follows the editing-surface canon (page-canon §4a / §7): back + eyebrow
«Контент-хаб», status pill, slug row (change = URL-change warning — the public URL is
`/pages/{tenantSlug}/{slug}`), ordered blocks (Заголовок · Текст · Кнопка · Вбудова ·
Зображення · Галерея) + «Додати блок» bottom-sheet, the **edit-live** notice (editing a
Published page updates the public site on save — no draft-of-published, decision #3),
and the contextual dock (Закрити · Guide · Зберегти/Опублікувати). This spec references
it as the navigation target and **does not restyle it**. The «+ Створити сторінку» link
routes to the create flow (`/admin/content/new`), which lands in the same editor shape.

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` (tenant unresolved) —
see [`../../page-canon.md`](../../../page-canon.md) §8.

| State | Handling (target canon) |
|---|---|
| `loading` | In-list hairline skeleton rows (title + sub placeholders) under the header — no separate `flow-panel`, no spinner. |
| `empty` | Quiet in-list message («Ще немає сторінок…») centred, with the same «+ Створити сторінку» inline link. No boxed state panel. |
| `ready` | The flat divided list of rows, terminated by a quiet «— кінець списку —» once everything is loaded (finite scroll). |
| `error` | Inline `role="status"` message above the list (localized domain-error text, mapped from `content.*` codes); the list stays rendered. |
| `permission-denied` (tenant unresolved) | Soft in-page state «Студію не визначено» — a gentle prompt, not a shell 403 panel. (Divergence flagged below; the shipped page renders a boxed `flow-state-panel` alert instead — realign to the soft state to match the practitioner canon.) |

## Accessibility

- Each row is a single, keyboard-focusable link/button (whole-row target); chevron is
  decorative (`aria-hidden`).
- Status is `dot + text`: never rely on the dot colour alone. Pills read as real
  localized text to screen readers («Чернетка / Опубліковано / Архів»).
- The list is a `list` / `listitem` structure with an `aria-label` («сторінки студії»);
  the page has an `sr-only` H1 region title.
- The create link is a normal focusable link with visible text; not an icon-only control.
- Mobile row min tap target ≥ 44px (row padding satisfies this); body/label sizes
  respect the washi ramp (mobile body ≥ 16px where inputs focus — n/a here, no inputs).
- Selected-row state (desktop) is not conveyed by the `--sel` wash alone — it also drives
  which page the editor pane shows and should carry `aria-current`.

## Discrepancies / backlog

- **#1959 / #1945 / #1867 — the shipped `Admin/Content/ContentHubPage.razor` deviates
  from canon.** It is built as an **admin master/inspector**, exactly the layers the
  flat canon removes. Under owner decision #1959 (Q3 = A) it is realigned to the **same
  flat divided list + master-detail (list → editor)** as the practitioner list. This
  pass reworks **spec + mockup only**; the code realign of the 426-line page is a
  **follow-up implementation task**. The concrete deviations to remove:
  - Uses `FlowAppView` with a `Toolbar` (title + **pill status-filter group**
    `Усі/Чернетки/Опубліковані/Архів` + a **prominent «Нова сторінка» `FlowButton`**
    with `add` icon). → Remove the toolbar; move create to the quiet inline
    «+ Створити сторінку» link under the list.
  - `Master` renders rows as **`FlowCard`-boxed items inside a `flow-panel`**
    (`ch-card-list` via `ContentPageFeedItem`) — card borders + panel box, not
    hairline-divided flat rows. → Replace with flat `--line`-divided rows (title +
    inline status pill + muted URL + chevron).
  - A separate **`Inspector` panel** shows a `flow-detail-list` summary plus standalone
    **Publish / Unpublish / Archive / Edit** `FlowButton`s (`PublishAsync` /
    `UnpublishAsync` / `ArchiveAsync` + query `?id=`) — exactly the summary+action layer
    the canon removes. → Remove the Inspector; selecting a row navigates straight into
    the block editor (`/admin/content/{Id}`). Lifecycle moves **into** the editor dock.
  - **`Forbidden` state** renders a boxed `flow-panel flow-state-panel` alert. → Replace
    with the soft in-page «tenant unresolved» state (mirrors the practitioner
    actor-unresolved decision — soft prompt, not a shell/boxed 403).
- **Status label is the raw C# status string.** The code renders `@_selectedPage.Status`
  and `flow-status-badge-{status.ToLowerInvariant()}` — not localized. Target canon shows
  localized «Чернетка / Опубліковано / Архів». Fix during realignment.
- **Pagination → finite scroll.** The shipped page uses a 20/page numbered prev/next
  (`_page` / `_totalPages`, `PageSize = 20`). Replace with **bounded scroll / load-more**
  (better on mobile) — but **never infinite**: the list has a clear end, marked by a
  quiet «— кінець списку —» terminus once everything is loaded (mirrors the practitioner
  owner decision).
- **Admin-only column? → No, by canon (open question flagged).** The shipped page has no
  owner/tenant column, and none is added: this surface is single-tenant (tenant resolved
  server-side), so every row belongs to the same studio and a tenant column would be
  redundant. The flat practitioner canon applies unchanged. **Open question:** if a
  future **platform super-admin** cross-tenant content view is ever needed, that is a
  *different* surface (different query, different route) and would warrant its own
  archetype decision — it is **not** in scope here and must not be retrofitted onto
  `/admin/content`. Do not invent it; raise it if the need appears.
- The public URL shape shown in rows (`/pages/{tenantSlug}/{slug}`) depends on the
  **public routing namespace decision #4** (content-hub-blueprint.md), still Website-owned
  and unresolved. The list uses the current `/pages/{tenantSlug}/{slug}` placeholder
  consistent with the shipped code; if decision #4 changes the namespace, update the
  muted-URL rendering here and in the editor slug row together.

Cross-links: FlowOS #1959 (this admin rework — owner decision Q3 = A), #1945 (the
practitioner flat-canon reference this mirrors), #1867 (the practitioner
rebuild/realignment target).
