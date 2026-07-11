# Gallery — spec

| field | value |
|---|---|
| **Type** | `Gallery` *(public name — no `Flow` prefix, §10)* |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Gallery.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §5a / §6a — the gallery is the same drum, horizontal |
| **Vocabulary** | DrumFeed *(horizontal)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

The canonical **horizontal photo barrel** — a scrollable drum of photos, the centred one forward, neighbours receding (§6a: "the gallery is the same drum, horizontal"). One implementation for profile / venues / public.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Items` | `IReadOnlyList<string>` | `[]` | **EditorRequired.** Photo srcs (`/media/{ref}` form). |
| `Label` | `string?` | `null` | `aria-label` for the list. |
| `Alt` | `string?` | `null` | Alt text for images. |
| `Editable` | `bool` | `false` | Own-mode management (#2324) — off by default, so every existing read-only call site is unaffected. When `true`, each cell gets a remove overlay and a trailing add-tile within the same drum geometry. |
| `OnRemove` | `EventCallback<string>` | — | Editable only. Fires with the bare item ref (stripped of the `/media/` prefix — see Behaviour). |
| `Removing` | `string?` | `null` | Editable only. Which item ref is mid-remove (disables its button, swaps its label). |
| `Uploading` | `bool` | `false` | Editable only. Shows a trailing spinner cell and disables remove/add controls. |
| `OnUpload` | `EventCallback<InputFileChangeEventArgs>` | — | Editable only. Wired to the trailing `InputFile`. |
| `CanAddMore` | `bool` | `true` | Editable only. `false` swaps the add-tile for `MaxReachedLabel` (the caller owns the cap logic, e.g. 12 — see `ProfileGalleryEditBody`). |
| `RemoveLabel` · `RemovingLabel` · `UploadingLabel` · `AddLabel` · `MaxReachedLabel` | `string` | English fallbacks | Editable-mode control text; callers pass localized values. |

## Behaviour (§6a)

- Horizontal drum: **centre tile in focus** (largest, full), neighbours recede sideways (scale + fade) — the **same perspective law as the feed, turned 90°** (perspective on the objects, no distortion). `role="list"` / `listitem`; lazy images.
- No section eyebrow («Галерея» label) — self-evident (§4).
- **Editable mode (#2324):** `Items` already carries resolved `/media/{ref}` srcs (unchanged from read-only mode) — `OnRemove`/`Removing` key off the bare ref, stripped from that same src internally (`ItemRefOf`), so callers don't hand over a second parallel ref list. The add-tile and `MaxReachedLabel` notice render as siblings *after* the `role="list"` drum, not inside it (mirrors the retired `/practitioner/media-library` page's structure, where the add control lived outside `.ml-grid`).

## Composition

- **Composed by:** `Profile` (practitioner/host — a student carries no gallery; read-only, and own-mode editable via `ProfileGalleryEditBody`'s `Editable="true"`), venue pages, public profile.

## Discrepancies / backlog

- ~~**Current impl is a plain horizontal scroll** — align to the ratified horizontal drum focus (centre-forward + recede/fade), sharing the feed perspective params. (#1886)~~ **RESOLVED** — the drum ships: `perspective: 820px` + `scroll-snap-type: x mandatory` on `.gallery`, a `gallery-depth` scroll-timeline (`animation-timeline: view(inline)`) driving `translateZ(-72px)/opacity .40` at the edges → `translateZ(28px)/opacity 1` at centre, with a flat `@supports not (animation-timeline: view())` fallback and a reduced-motion branch. Verified `src/Web/FlowOS.Web/Components/Shared/Gallery.razor.css:13-38` (canon-rot sweep #2460).
