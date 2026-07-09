# Practitioner media library (`/practitioner/media-library`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/media-library` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/MediaLibraryPage.razor` |
| **Layout** | PractitionerGateLayout |
| **Auth** | auth (gate) + `AuthorizationPolicies.Practitioner` (RequireRole Teacher, per #1847) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop |
| **Mockup** | `./mockup.html` |
| **Эталон** | component-canon §6a (gallery = horizontal drum) |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Management surface for the practitioner's **profile gallery** — the same `GalleryRefs` that `/practitioner/profile` renders as the hero's gallery drum (page-canon §5a). Upload up to 12 photos, remove any of them; this is the CRUD backing screen for that gallery, not the gallery itself.

## Entry point (target — #2315 canon decision, not yet built)

This route is **genuinely orphaned** (zero inbound links from any nav/shell/ring — #2311 audit). Unlike Практика/Довіра (deliberately hidden from the public hero, and folding into Settings — see `../trust/spec.md`), the gallery **is** shown on the hero, so this stays a **Profile** concern, not Settings or the feed. **Ratified resolution defers to the already-ratified `Profile` component spec** (`docs/ui/components/Profile/spec.md`, "ratified (smith) — incl. owner edit-form (§4a)"), which documents own-mode editing as a category **drum** (Фото · Основне · Дисципліни · **Галерея**) inside Profile itself, with the contextual dock — not a navigated-to route (that drum is spec'd but not yet built; today `Profile.razor`'s only own-mode edit affordances are avatar upload + inline location). This page's upload/remove/12-cap logic becomes the **Галерея** category's implementation; the standalone route retires once that drum ships (in the interim it may serve as a deep-link fallback, mirroring the `#1890` settings pattern). Tracked as **#2324**, which also folds in this spec's canon fixes below (render as the canon horizontal drum instead of a flat grid, fix the stuck-loading-forever gap on an unresolvable actor id, `role="alert"` on the error banner). See page-canon §6 "Practitioner orphan-route resolutions" for the full per-route table.

## Component inventory

Nothing canon-composed. A bare CSS `.ml-grid` thumbnail grid, an `<InputFile>` hidden behind a styled `<label>` "add" tile, a per-thumb hover-overlay remove button, and one shared inline message banner for both success and error feedback.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | 4 skeleton thumbnails (`.ml-thumb--skeleton`), `aria-busy="true"`. |
| empty (zero photos) | A plain `<p>` "empty" message rendered *below* the (empty) grid — the add-tile still shows since it renders unconditionally when count < 12, so the empty state and the always-present add-affordance coexist rather than the add-tile being the sole focal empty-state action. |
| mutation pending (upload) | An extra `.ml-thumb--uploading` skeleton-with-spinner tile appended to the grid; the add-label swaps its own text to "Uploading…" too — **two simultaneous loading indicators for one action**. |
| mutation pending (remove) | The specific thumb's remove button disables and swaps its label to "Removing…"; every other remove button and the add control also disable for the duration (`_removing is not null` gates the file input too). |
| validation failure (client-side, pre-upload) | Oversized (>10MB) or disallowed content-type is rejected **before** any network call, surfaced through the same shared message banner as a server error. |
| mutation failure (server) | `InvalidOperationException.Message` shown verbatim in the banner; any other exception type falls back to a generic `Common.UnexpectedError` string (the one page in this facet that does NOT leak a raw exception for unknown failure types). |
| max reached (12 photos) | Add-tile is replaced by a static "max reached" notice — no upload affordance at all past the cap. |
| forbidden (403) | Not handled here — relies on `PractitionerGateLayout` + the `Practitioner` policy. |

## Behaviour

- On param-set, loads the actor's own practitioner profile and reads `GalleryRefs` from it — if the actor id can't be resolved, the page silently stays in `_loading = true` forever (no navigate-away, no error — see Discrepancies).
- Upload: client validates size/type first, then streams the file through `AddGalleryItemAsync`; the response's `GalleryRefs` becomes the new source of truth for the grid (no optimistic insert).
- Remove: calls `RemoveGalleryItemAsync` by gallery ref string; same replace-from-response pattern.
- The add affordance is a `<label for="ml-file-input">` wrapping a visually-hidden `<InputFile>` — a real, accessible file-trigger pattern (not a fake button opening a hidden native input via JS).
- Hard cap of 12 photos enforced purely by hiding the add control once `_galleryRefs.Count >= 12` — no removal is forced, just no more additions.

## Discrepancies / backlog

- **The gallery is a bare thumbnail grid**, not the canon horizontal drum described in component-canon §6a: *"The gallery (profile) is the same drum, horizontal — centre tile in focus."* `/practitioner/profile` reads from the same `GalleryRefs` and, per that page's own spec, should render this data as the perspective drum; this management page renders it as a flat CSS grid instead. The two surfaces for the *same data* use two different visual languages.
- **Unresolvable actor id leaves the page stuck on the loading skeleton forever** — every sibling page in this facet at least navigates away or shows an empty/error state; this one has no fallback at all.
- **Two loading indicators fire simultaneously during upload** — the appended "uploading" tile *and* the add-label's text swap both signal the same in-flight operation.
- **Error banner uses `role="status"`, not `role="alert"`** — same accessibility gap already flagged on `/practitioner/collaborations`.
- **Client-side validation errors and server errors share one message banner with no visual distinction** — a rejected-before-upload (bad type/size) and a genuine server failure read identically to the user.
