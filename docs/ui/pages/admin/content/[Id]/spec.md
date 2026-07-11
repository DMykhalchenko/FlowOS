# Edit content page (`/admin/content/{Id}`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/content/{Id:guid}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Content/EditContentPage.razor` |
| **Layout** | AdminDisciplineGateLayout (nests `MainLayout` — see `../../notifications/spec.md` Discrepancies) |
| **Auth** | gate / auth |
| **Archetype** | Admin — see [`../../../../archetypes.md`](../../../../archetypes.md) |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-CONTENT-HUB-001 |
| **Status** | washi-done — this pass |

## Purpose

Edits an existing `ContentPage`: title, slug, blocks, and the optional SEO fields (`MetaTitle`/`MetaDescription`/`OgImageUrl`, collapsed behind a `<details>` disclosure), plus lifecycle transitions (Publish / Unpublish / Archive) gated by current status. See `../spec.md` §Domain grounding for the underlying `ContentPage` aggregate/commands this implements — this spec covers only the route-level page.

## Component inventory

`FlowCreatePanel` (title = the page's own title once loaded, `ParentHref="/admin/content"`) · status + updated-at meta row · `EditForm`/`DataAnnotationsValidator` · `FlowForm`/`FlowField`/`FlowInput` (Title, Slug, SEO fields inside a native `<details>`) · `ContentBlockEditor` · lifecycle `FlowButton`s (Publish / Unpublish / Archive — destructive style for Archive) shown conditionally by `_page.Status`.

## Behaviour

Loads the page by `Id` on init; if `Slug` changed on save, calls `ChangeSlugAsync` **before** `UpdatePageWithBlocksAsync` (two sequential commands per save when the slug changed — no atomic combined call). A slug edit raises the `cf-slug-warn` alert with an acknowledge checkbox and blocks Save until it is ticked (`CanSave => !_slugChanged || _slugChangeAcknowledged`). Lifecycle actions (Publish/Unpublish/Archive) go through an inline confirm row (`RequestConfirm` → Yes/No), per page-canon §5a — each re-fetches and re-renders `_page` on success. A Published page carries a persistent `cf-live-warn` edit-live notice.

## Required states (page-canon §8)

| State | Trigger | Behaviour in code |
|---|---|---|
| loading | `LoadPageAsync` on init | Plain `flow-panel[aria-busy]` "Loading…" text, no skeleton. |
| not found | `GetPageAsync` returns `null` | Dedicated `flow-state-panel[role=alert]` not-found copy — page returns to a clean state, no stale form left behind. |
| forbidden | Tenant claim doesn't resolve | `flow-state-panel[role=alert]`, access-unavailable copy; checked *before* the not-found path. |
| ready (Draft) | Page loaded, status Draft | Full form + lifecycle row showing **Publish** + **Archive** (no Unpublish — status-gated per `_page.Status` checks). |
| ready (Published) | Page loaded, status Published | Form + **Unpublish** + **Archive** (no Publish). |
| ready (Archived) | Page loaded, status Archived | Form only — neither Publish nor Unpublish shown (status check excludes Archived from both), **Archive still shown** since its guard is `Status != "Archived"`... which is false here, so actually Archive is hidden too. Net: an Archived page's lifecycle row is empty. |
| validation failure | Title/Slug empty or invalid on save | Inline `DomainErrorLocalizer`-mapped message (`content.*` codes) or per-field `ValidationMessage`; form stays editable. |
| mutation success (save) | `SaveAsync`/lifecycle calls succeed | Inline success message (`flow-inline-message-success`) + `_page` repopulated from the response — no navigation away, unlike the create page. |

## Discrepancies / backlog

- ~~**No confirmation dialog on Publish/Unpublish/Archive**, despite the domain blueprint (`../spec.md` §Editing rules) explicitly calling for "state-changing actions require confirmation" — the code fires the command directly on click.~~ **RESOLVED (#2449)** — each lifecycle button calls `RequestConfirm(...)` and the action only fires from the inline Yes/No confirm row, verified `src/Web/FlowOS.Web/Components/Pages/Admin/Content/EditContentPage.razor:118,126,134` and `:140-146` (canon-rot sweep #2449).
- ~~**No "edit-live" warning** on a Published page — the same blueprint section calls for a persistent non-blocking notice when editing a live page; the code has no such banner today.~~ **RESOLVED (#2449)** — a persistent `cf-live-warn` note renders whenever `Status == "Published"`, verified `EditContentPage.razor:46-50` (canon-rot sweep #2449).
- ~~**Slug change is not visually distinguished** from any other field edit — the blueprint frames slug change as "a deliberate action with its own confirmation" (link-breakage risk); in code it's just another `FlowInput`, detected only by string-comparing old vs new slug at save time.~~ **RESOLVED (#2449)** — a slug edit raises the `cf-slug-warn` alert with an acknowledge checkbox, and Save is gated on it (`CanSave => !_slugChanged || _slugChangeAcknowledged`), verified `EditContentPage.razor:64-70` and `:178` (canon-rot sweep #2449).
- Reuses the `MainLayout`-vs-archetypes.md-sidebar drift documented once in `../../notifications/spec.md`.
