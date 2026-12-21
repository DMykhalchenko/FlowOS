# Practitioner media library (`/practitioner/media-library`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/media-library` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Practitioner/MediaLibraryPage.razor` (redirect stub) → content now in `src/Web/FlowOS.Web.UI/Components/Shared/Settings/ProfileGalleryEditBody.razor` |
| **Layout** | `MainLayout` (redirect stub) |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | *(the prior mockup described the retired flat-grid UI; not superseded with a new one — the target surface is Profile's §4a edit-form drum, per AGENTS.md "never invent a parallel mockup/artifact")* |
| **Эталон** | component-canon §6a (gallery = horizontal drum) |
| **Status** | retired (#2324) — this route is now a deep-link fallback redirecting to `/practitioner/profile/edit?active=gallery`, not a rendering surface |

## Purpose

Management surface for the practitioner's **profile gallery** — the same `GalleryRefs` that `/practitioner/profile` renders as the hero's gallery drum (page-canon §5a). Upload up to 12 photos, remove any of them. This content now lives in Profile's own §4a edit-form drum as the «Галерея» category, rendered by `ProfileGalleryEditBody` (see `../profile/edit/spec.md` and `docs/ui/components/Profile/spec.md`); the sections below document its rendering/behaviour inline (retained here since the logic carried over largely unchanged, minus the page-level chrome and the canon fixes noted in Entry point).

## Entry point — resolved (#2324, ratified by #2315)

This route was **genuinely orphaned** (zero inbound links from any nav/shell/ring — #2311 audit). Unlike Практика/Довіра (deliberately hidden from the public hero, folded into Settings — see `../trust/spec.md`), the gallery **is** shown on the hero, so this stayed a **Profile** concern, not Settings or the feed. Ratified resolution shipped: folded into Profile's own §4a edit-form drum (`docs/ui/components/Profile/spec.md`) as a new **«Галерея»** category — `ProfileGalleryEditBody`, hosted by the new `/practitioner/profile/edit` page (`SettingsShell` reused as-is; §4a is one canonical editing-surface pattern, not settings-only despite the shared component's historical naming). `Фото`/`Основне`/`Дисципліни` (the drum's other spec'd categories) remain unbuilt — out of this task's scope. `MediaLibraryPage.razor` is now a 10-line deep-link fallback (`Nav.NavigateTo("/practitioner/profile/edit?active=gallery")`), the same pattern `PracticeSettingsPage.razor`/`TrustLedgerPage.razor` established for #1890/#2323. An own-mode entry point was also added to `Profile.razor` itself (an edit-entry link near the gallery section, reachable even at zero photos — previously the whole section, including any way to reach an editor, was hidden when `GalleryRefs.Count == 0`). See page-canon §6 "Practitioner orphan-route resolutions" for the full per-route table.

## Component inventory

**Canon-fixed (#2324).** Renders via the shared `Gallery` component (component-canon §6a, `Components/Shared/Gallery.razor`) with its new `Editable="true"` mode — the same horizontal perspective drum `/practitioner/profile` already used read-only, now extended (not duplicated) with a per-cell remove overlay and a trailing add-tile. `FlowIcon` is not used here (no icon in this category); one shared `flow-inline-message` banner for success/error feedback.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain text (`MediaLibrary.Loading`), `aria-busy="true"`. |
| empty (zero photos) | A plain `<p>` "empty" message (`.pge-empty`) rendered above the drum — the add-tile still shows since it renders unconditionally when count < 12. |
| mutation pending (upload) | An extra uploading cell (spinner) appended to the drum; the add-label swaps its own text to "Uploading…" too — same two-simultaneous-indicators shape as the retired page, carried over unchanged (not part of #2324's fix list). |
| mutation pending (remove) | The specific cell's remove button disables and swaps its label to "Removing…"; every other remove button and the add control also disable for the duration. |
| validation failure (client-side, pre-upload) | Oversized (>10MB) or disallowed content-type rejected **before** any network call, surfaced through the same shared message banner as a server error. |
| mutation failure (server) | `InvalidOperationException.Message` shown verbatim in the banner; any other exception type falls back to `Common.UnexpectedError`. |
| max reached (12 photos) | Add-tile is replaced by a static "max reached" notice (`.gallery-max-notice`) — no upload affordance at all past the cap. |
| forbidden (403) | Not handled by the body itself — relies on `EditProfilePage`'s own auth handling, same as every other settings-shaped category body in this codebase. |
| unauthenticated / unresolvable actor id | **Fixed (#2324)** — the retired page's early `return` inside `OnParametersSetAsync` skipped setting `_loading = false`, leaving the skeleton spinning forever. `ProfileGalleryEditBody` wraps its actor-resolution + fetch in `try/finally`, so `_loading` always ends up `false` regardless of outcome. |

## Behaviour

- On init (`OnInitializedAsync`, not param-set — the body mounts once per category activation, matching `PracticeSettingsBody`/`TrustLedgerSettingsBody`), loads the actor's own practitioner profile and reads `GalleryRefs` from it.
- Upload: client validates size/type first, then streams the file through `AddGalleryItemAsync`; the response's `GalleryRefs` becomes the new source of truth for the drum (no optimistic insert).
- Remove: calls `RemoveGalleryItemAsync` by gallery ref string; same replace-from-response pattern. `Gallery`'s `Editable` mode strips the `/media/` prefix internally so the body only ever hands `Gallery` the same `/media/{ref}` src list it already builds for read-only rendering.
- The add affordance is a `<label>` wrapping a visually-hidden `<InputFile>` — a real, accessible file-trigger pattern (not a fake button opening a hidden native input via JS); `::deep .gallery-add-input` in `Gallery.razor.css` hides it (same #1331/#2018 gotcha the retired page's CSS also had to work around).
- Hard cap of 12 photos enforced purely by hiding the add control once `_galleryRefs.Count >= 12` — no removal is forced, just no more additions.
- The contextual dock's «Зберегти»/Save key is relabelled "Done"/«Готово» and permanently enabled (`Dock.SetCanSave(true)`) — every upload/remove already persists immediately, so there is no pending write to commit; pressing it just closes back to `/practitioner/profile`, same as «Закрити».

## Discrepancies / backlog — resolved (#2324)

Both DoD-listed fixes below are implemented; the two carried-over cosmetic quirks (dual loading indicators, unstyled client-vs-server error distinction) were out of #2324's scope and remain open, same as before.

- ~~The gallery is a bare thumbnail grid, not the canon horizontal drum~~ — now uses the shared `Gallery` component's `Editable` mode (component-canon §6a), the same drum `/practitioner/profile` renders read-only.
- ~~Unresolvable actor id leaves the page stuck on the loading skeleton forever~~ — fixed, see Required states above.
- ~~Error banner uses `role="status"`, not `role="alert"`~~ — fixed: the error case now uses `role="alert"`, success stays `role="status"`.
- **Still open, not in #2324's scope**: two loading indicators fire simultaneously during upload (the appended spinner cell *and* the add-label's text swap); client-side validation errors and server errors still share one message banner with no visual distinction.
