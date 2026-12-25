# Edit content page (`/admin/content/{Id}`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/content/{Id:guid}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Content/EditContentPage.razor` |
| **Layout** | AdminDisciplineGateLayout (nests `MainLayout` — see `../../notifications/spec.md` Discrepancies) |
| **Auth** | gate / auth |
| **Archetype** | Admin — see [`../../../../archetypes.md`](../../../../archetypes.md) |
| **Mockup** | removed (#10828 layer 6) — the board is the only visual source, see [`board-index.md`](../../../../redesign/board-index.md) |
| **Эталон** | TRC-CONTENT-HUB-001 |
| **Status** | washi-done — this pass |

## Purpose

Edits an existing `ContentPage`: title, slug, blocks, and the optional SEO fields (`MetaTitle`/`MetaDescription`/`OgImageUrl`, collapsed behind a `<details>` disclosure, with a live search/share preview — see SEO preview below), plus lifecycle transitions (Publish / Unpublish / Archive) gated by current status. See `../spec.md` §Domain grounding for the underlying `ContentPage` aggregate/commands this implements — this spec covers only the route-level page.

## Component inventory

`FlowCreatePanel` (title = the page's own title once loaded, `ParentHref="/admin/content"`) · status + updated-at meta row · `EditForm`/`DataAnnotationsValidator` · `FlowForm`/`FlowField`/`FlowInput` (Title, Slug, SEO fields inside a native `<details>`) · `OgImagePicker` (#4846, own canon at `../../../components/OgImagePicker/spec.md`) directly under the OG image `FlowLineField` · `SeoPreviewCard` (#2270, own canon at `../../../components/SeoPreviewCard/spec.md`) inside the same disclosure · `ContentBlockEditor` · lifecycle `FlowButton`s (Publish / Unpublish / Archive — destructive style for Archive) shown conditionally by `_page.Status`, still page-level and still each behind its own confirm (unchanged by #5611 below).

**Save lives on the contextual dock, not a page-level button (#5611).** The form carries no visible submit control — a hidden `<button type="submit" class="sr-only">` keeps native Enter-to-submit working for keyboard users, matching the practitioner-side sibling `EditPlatformContentPage.razor` (`/practitioner/content/{Id:guid}`). `RefreshDock` (called from `OnAfterRender`) wires the shell's `ShellDockState` with two keys: Close (→ `/admin/content`) — the Guide placeholder that used to stand between them was removed by the owner's decision (#9682) — and the primary Save key (`DockSaveAsync`, disabled while `!CanSave` or a save is in flight, labelled `EditContent.Saving` mid-request). This was the last surface where component-canon §4a's "never a centred `form-actions` row" ban was violated in practice — the route's own top-level spec (`../spec.md`) already asserted the whole lifecycle lived in the dock; the code did not, for Save, until this fix. Publish/Unpublish/Archive stay exactly where they were, page-level and confirmed — this only moves Save.

## SEO preview (#2270)

The SEO `<details>` disclosure holds the three raw `FlowLineField`s and, below them, a `SeoPreviewCard` reflecting the same bound model fields **plus the editor's own `_blocks`** (`Blocks="@_blocks"`, #4845) — a Google-style search-result block and a social/share-card block, updating when a field **commits** (blur/Enter — `FlowLineField` binds on `onchange`, not `oninput`, so this is not a per-keystroke preview). Fallback logic calls `SeoMetadata.Effective` — the same method `PublicContentPage.razor`'s `HeadContent` calls — rather than a copy: a blank `MetaTitle` falls back to `Title`; a blank `MetaDescription` falls back to an excerpt of the page's first rich-text block, and to `Title` only when the page has no text at all; a blank `OgImageUrl` falls back to the first image block, then the platform default share asset — the card is never actually imageless. The URL line's tenant-slug segment is a placeholder (no tenant-slug field reaches the Web admin layer today) — see the component's own Discrepancies.

Each of the three fields carries its `EditContent.*Placeholder` resx string as `FlowLineField`'s `Hint` parameter (#4844) — three untranslated-jargon labels (`Meta-заголовок`, `Meta-опис`, `URL зображення OG`) previously had no explanation of what they do or where the values come from; the guidance existed in both locale resx files already but nothing rendered it. Same fix on `/practitioner/content/{Id:guid}` (`EditPlatformContentPage`, the practitioner-side twin of this editor).

Each field also carries `MaxLength` (the persisted column width) and `CounterThreshold` (the practical limit — where a search-snippet/share-card actually truncates, deliberately different from the column width) — see `FlowLineField`'s own canon (#4847): MetaTitle `MaxLength=300` `CounterThreshold=SeoMetadata.TitleExcerptMaxLength` (60), MetaDescription `MaxLength=500` `CounterThreshold=SeoMetadata.DescriptionExcerptMaxLength` (155), OgImageUrl `MaxLength=1000` `CounterThreshold=1000` (no separate practical limit exists for a URL, so the counter tracks the same cap the `maxlength` attribute enforces). Before #4847 the only limits were the persistence-layer column widths, invisible to the host until `SaveChanges` failed as a raw database error; `maxlength` now makes that unreachable from the form, and the counter surfaces the *practical* limit the column width never represented.

Directly under the OG image field, `OgImagePicker` (#4846, own canon at `../../../components/OgImagePicker/spec.md`) offers thumbnails of the images already referenced by this page's own `Image`/`Gallery` blocks plus an "upload new" trigger — the manual URL field above stays the fallback for an externally-hosted asset. Picking or uploading writes into the same `_model.OgImageUrl` the field already binds; no new domain command exists, the value still travels through the existing `UpdatePageWithBlocksAsync` Save. Upload goes through `ContentAdminClient.UploadOgImageAsync`, tenant-**public**-scoped (`MediaScope.ForPublicTenant`) — not `ForTenant` — because the OG image is read by anonymous social crawlers on the published public page.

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
| mutation success (save) | `SaveAsync`/lifecycle calls succeed | Inline success message (`flow-inline-message-success`) + `_page` repopulated from the response — no navigation away, unlike the create page. A new message is brought to the middle of the view (`FlowRevealedMessage`), so the dock on a phone does not cover it (#13490). |

## Discrepancies / backlog

- ~~**No confirmation dialog on Publish/Unpublish/Archive**, despite the domain blueprint (`../spec.md` §Editing rules) explicitly calling for "state-changing actions require confirmation" — the code fires the command directly on click.~~ **RESOLVED (#2449)** — each lifecycle button calls `RequestConfirm(...)` and the action only fires from the inline Yes/No confirm row, verified `src/Web/FlowOS.Web/Components/Pages/Admin/Content/EditContentPage.razor:118,126,134` and `:140-146` (canon-rot sweep #2449).
- ~~**No "edit-live" warning** on a Published page — the same blueprint section calls for a persistent non-blocking notice when editing a live page; the code has no such banner today.~~ **RESOLVED (#2449)** — a persistent `cf-live-warn` note renders whenever `Status == "Published"`, verified `EditContentPage.razor:46-50` (canon-rot sweep #2449).
- ~~**Slug change is not visually distinguished** from any other field edit — the blueprint frames slug change as "a deliberate action with its own confirmation" (link-breakage risk); in code it's just another `FlowInput`, detected only by string-comparing old vs new slug at save time.~~ **RESOLVED (#2449)** — a slug edit raises the `cf-slug-warn` alert with an acknowledge checkbox, and Save is gated on it (`CanSave => !_slugChanged || _slugChangeAcknowledged`), verified `EditContentPage.razor:64-70` and `:178` (canon-rot sweep #2449).
- Reuses the `MainLayout`-vs-archetypes.md-sidebar drift documented once in `../../notifications/spec.md`.
