# Admin Content Hub (`/admin/content`) — page spec

Board: `canvas/ContentPage.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

| field | value |
|---|---|
| **Route** | `/admin/content` — **a redirect, not a screen**. The editor routes (`/admin/content/new`, `/admin/content/{Id:guid}`) are **unchanged** — a create/edit surface is a form, and a form is not folded (page-canon §6). |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Admin/Content/ContentHubPage.razor` (a redirect: `OnInitialized` → `/settings?active=space-pages`) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — the surface is a **settings catalogue** now, not a page |
| **Canon** | [`../../settings/spec.md`](../../settings/spec.md) → Простір → Сторінки студії · page-canon §6 |
| **Status** | **retired as a screen** — folded into the «Сторінки» feed cell by #2510/#2473, then moved into the settings tree by #6954 (epic #6941). |

> **The list as built (#13441, boards `ContentPages` / `DeskContentPages`, which win over the drum described below):** the key «Нова сторінка» first; rows with the title, the public address of a published page or
> «ще не опублікована», the status and the day; a note under the list about the «Сторінки» tile; a 760px column from 1024px. The space's eyebrow of the board is #13443.

## What this route is

**Nothing renders here.** `/admin/content` redirects to **Простір → Сторінки студії** (`/settings?active=space-pages`, `ContentPagesSettingsBody`), so existing links and bookmarks land on the catalogue that replaced it. (It redirected to the «Сторінки» feed cell between #2510 and #6954; that cell is gone — the catalogue is a settings category now.)

The **editor is untouched**. It was always the real destination of this list — the whole page lifecycle (Чернетка → Опубліковано → Архів, slug change, edit-live notice) already lived inside the editor's dock, which is exactly why this list had no per-row actions to map. The fold moves the index; it does not touch the thing the index points at.

## The one that isn't an event

This is the **first folded cell whose items are not events**, and page-canon §6 provides for it: *"a cell whose items are **not time-shaped** (a product catalogue, a practitioner roster) declares that, and states what bounds it instead."* Declared here:

- **A page is a document, not something that happens at a time.** A 90-day window — the bound «Оплати» and «Досягнення» use — would be **nonsense** here: it would hide the studio's own *About* page for the crime of being old.
- **What bounds it instead: the tenant's page set itself.** A studio has a handful of pages, not thousands. The cell loads **all** of them. No date window, no «Show more» — and, deliberately, **no arbitrary page-size cap**: a cap that silently drops the 21st page is not a bound, it is a lie. (That is the `/admin/practitioners` defect, recorded during the #2473 inventory: a hard limit of 20 rows with no page 2.)
- **The axis still means something — through STATUS**, exactly as «Оплати» does. A **draft** is what the operator has yet to do (publish it) → above «зараз». **Published** and **archived** pages are the settled half → below, newest-updated first.
- **That is the order of the settings list too (#11449).** The cell is retired; its successor, the pages list of `/settings` (studio and teacher), reads the same way, and the repository says it: a draft first, then the newest edit, the page id last — `ContentPageRepository` and `PlatformContentPageRepository` order by status band, `UpdatedAt` desc, id, so a page boundary neither drops nor repeats two pages saved in one instant. The public lists (`/s/{slug}`, `/p/{slug}`) carry published pages only and read newest first, the id last.

## Where each capability went

| The retired screen could… | …and now |
|---|---|
| list the studio's pages | the **drum** — same rows, on the «зараз» axis: drafts above (your move), published/archived below. |
| open a page in the editor (whole-row link) | **the row's next-move, unchanged** — it still opens the editor. This row *does* open something, so unlike «Досягнення» it keeps its chevron. It **navigates** rather than opening a detail sheet, because the editor is a **form** and stays one; a sheet would only repeat the row and offer a button to leave it. |
| **«Show more»** (accumulating loader) | gone — the cell loads the whole (small) set. See above. |
| **«+ Створити сторінку»** | a **group-level trigger** on the cell → `/admin/content/new`, the editor. Above the drum, reachable with zero pages. |
| the status pill (dot + text) | **the axis, plus the row.** Status now *places* the row; it also still reads on it. |

## Dropped, on purpose and on the record

- **Nothing.** This is the rare fold that costs no capability: the screen carried no per-item action (the lifecycle was already in the editor), no filter, and no bulk operation. Its two page-level affordances (create, load-more) map to a group trigger and to "load it all" respectively. Recorded explicitly, because a fold that claims to lose nothing should have to say so and be checked, rather than leaving the reader to assume.
- **Not a vocabulary retirement either:** this page used **bespoke markup** (`ch-*`), not `FlowAdminList` or `FlowDataGrid`, so it does not move the counter toward retiring those two (#2469).

## Discrepancies / backlog

- The public URL shape shown on rows (`/pages/{tenantSlug}/{slug}`) still depends on the **public routing namespace decision #4** (content-hub-blueprint.md), unresolved. Carried over unchanged into the cell's row; if decision #4 changes the namespace, update it in the cell and the editor's slug row together.
- **Platform super-admin cross-tenant content view:** still not in scope, and must not be retrofitted onto this route (it is a different query and a different surface). Raise it if the need appears.
- Anything else about the pages surface belongs in [`pages/me/feed/spec.md`](../../me/feed/spec.md).
