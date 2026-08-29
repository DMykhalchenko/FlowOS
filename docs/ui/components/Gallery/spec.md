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
| `FocusRef` | `string?` | `null` | The practitioner-designated **default photo** (#3310), as a bare item ref. The cell carrying it is the one marked `data-gallery-focus`; `null` (or a ref no longer in `Items`) falls back to the middle tile. |
| `OnSetDefault` | `EventCallback<string>` | — | Editable only. Fires with the bare item ref when a cell's default-chip is pressed — pressing the **current** default's chip means *unmark* (the caller clears it). |
| `SettingDefault` | `string?` | `null` | Editable only. Which item ref is mid-write (disables its key, swaps its label). |
| `OnRemove` | `EventCallback<string>` | — | Editable only. Fires with the bare item ref (stripped of the `/media/` prefix — see Behaviour). |
| `Removing` | `string?` | `null` | Editable only. Which item ref is mid-remove (disables its button, swaps its label). |
| `Uploading` | `bool` | `false` | Editable only. Shows a trailing spinner cell and disables remove/add controls. |
| `OnUpload` | `EventCallback<InputFileChangeEventArgs>` | — | Editable only. Wired to the trailing `InputFile`. |
| `CanAddMore` | `bool` | `true` | Editable only. `false` swaps the add-tile for `MaxReachedLabel` (the caller owns the cap logic, e.g. 12 — see `ProfileGalleryEditBody`). |
| `RemoveLabel` · `RemovingLabel` · `UploadingLabel` · `AddLabel` · `MaxReachedLabel` · `SetDefaultLabel` · `DefaultBadgeLabel` · `ShortDefaultLabel` · `SettingDefaultLabel` | `string` | English fallbacks | Editable-mode control text; callers pass localized values. `SetDefaultLabel`/`DefaultBadgeLabel` are the chip's full phrases (its `aria-label`); `ShortDefaultLabel` is what a 118px-wide tile can actually show. |

## Behaviour (§6a)

- Horizontal drum: **centre tile in focus** (largest, full), neighbours recede sideways (scale + fade) — the **same perspective law as the feed, turned 90°** (perspective on the objects, no distortion). `role="list"` / `listitem`; lazy images.
- **Resting focus at load (#3303).** The drum opens with a **designated focus tile centred**, its neighbours peeking to either side — the same logic the vertical feed drum and the tab ring (`FlowRing`) follow: a chosen cell is the resting centre, **never flush-left and never necessarily the first**. The focus cell is marked in markup with `data-gallery-focus`, exactly as the feed marks `data-fd-now`, and `js/app.js` lands the scroll on it using **layout geometry** (`offsetLeft`/`offsetWidth`, never `getBoundingClientRect` — the tiles carry a scroll-timeline `translateZ`) and an **instant** scroll (a rest state, not a motion — so it is reduced-motion-safe unconditionally, as `feed-focus.js` is). CSS alone cannot set an initial scroll offset (the 42% side padding lands a tile dead-centre at only one width, and browsers do not perform an initial scroll-snap), so the offset is applied here, from the external script — never an inline `<script>` the CSP would strip (§10 / #602). **The focus is the practitioner's designated default photo (`FocusRef`, #3310) when they have chosen one, and the middle tile (`(Count-1)/2`) when they have not** — same markup, same centring code either way. A `FocusRef` that is no longer in `Items` (its photo was deleted elsewhere) falls back to the middle rather than losing the focus marker altogether.

- **Designating the default (editable mode, #3310).** The choice is a **per-cell secondary action**, not a page-level one — it acts on the tile it sits on. Its **state and its control are the same object**: a compact **chip** at the tile's top-left (`◆` + short label when designated, `◇` + short label when not) which toggles the choice, so pressing the chosen tile's chip un-designates it — an undo that does not cost the practitioner the photo. It is deliberately **not** a second key in the remove-overlay: two full-width keys stacked there is exactly the "stack of full-width buttons" component-canon §4 forbids (and the `FullWidthButtonGuardTests` ratchet enforces). State is carried by the mark **plus** the chip's ring and its `aria-pressed`, never by colour alone; the chosen tile's chip stays visible **without hover** (on touch there is no hover to reveal it), while the other tiles' chips ride the overlay's reveal. Each press persists immediately — this surface has no batch commit — and is disabled while the drum is otherwise mutating (upload / remove / another default write in flight), for the same reason the add-tile is. Removing the default photo clears the designation server-side (the drum falls back to the middle tile); adding or removing any *other* photo leaves it intact.
- No section eyebrow («Галерея» label) — self-evident (§4).
- **No scroll chrome (#3355).** The drum scrolls horizontally and shows **no scrollbar** — a visible one would be drawn across the edge mask that makes the outer tiles dissolve. Since the scrollbar rule is now ONE global rule (`component-canon` §4), this is not the component's own CSS: the root carries the named **`.scroll-chrome-none`** opt-out, and `GalleryTests.Root_CarriesTheScrollChromeOptOut` guards that it stays there. Do not re-add a local `scrollbar-width: none` — a component that out-specifies the global rule is the drift the hoist removed.
- **Editable mode (#2324):** `Items` already carries resolved `/media/{ref}` srcs (unchanged from read-only mode) — `OnRemove`/`Removing` key off the bare ref, stripped from that same src internally (`ItemRefOf`), so callers don't hand over a second parallel ref list. The add-tile and `MaxReachedLabel` notice render as siblings *after* the `role="list"` drum, not inside it (mirrors the retired `/practitioner/media-library` page's structure, where the add control lived outside `.ml-grid`).

## Composition

- **Composed by:** `Profile` (practitioner/host — a student carries no gallery; read-only, and own-mode editable via `ProfileGalleryEditBody`'s `Editable="true"`), venue pages, public profile.

## Discrepancies / backlog

- ~~**Current impl is a plain horizontal scroll** — align to the ratified horizontal drum focus (centre-forward + recede/fade), sharing the feed perspective params. (#1886)~~ **RESOLVED** — the drum ships: `perspective: 820px` + `scroll-snap-type: x mandatory` on `.gallery`, a `gallery-depth` scroll-timeline (`animation-timeline: view(inline)`) driving `translateZ(-72px)/opacity .40` at the edges → `translateZ(28px)/opacity 1` at centre, with a flat `@supports not (animation-timeline: view())` fallback and a reduced-motion branch. Verified `src/Web/FlowOS.Web/Components/Shared/Gallery.razor.css:13-38` (canon-rot sweep #2460).
- ~~**The drum opens flush-left, not on a focus tile** — the scroll-snap centres a tile only once you scroll; at load `scrollLeft=0` leaves the first tile off-centre (measured +30px at 390 / +17px in the 520px profile column) and no browser initial-snaps. Re-reported as "не отцентрована". (#3303)~~ **RESOLVED** — the drum now lands on its designated focus tile at load (see *Resting focus* above): the middle tile is marked `data-gallery-focus` and `js/app.js` centres it via layout geometry, instant. Verified live at 390/1440 (Δ=−1px both) and guarded by the `gallery-drum-opens-on-focus` claim (`.claude/skills/verify/scripts/claims.js`).
- **RESOLVED (#2487).** Owner report: upload appeared broken and the surface didn't look canonical. Three implementation bugs, not a design disagreement (the intended design — hidden native input, styled label trigger — was always canon-consistent):
  1. `::deep .gallery-add-input` (nothing before `::deep`) never compiled into the served CSS bundle at all — verified against the actual output: every other `.gallery-*` rule got its Blazor scope-attribute suffix, this one silently didn't. The raw unstyled native file input rendered fully visible next to the styled add-tile. Fixed by wrapping the label + `InputFile` in a real `.gallery-add` DOM ancestor for `::deep` to anchor on.
  2. `disabled="@(...)"` on `<InputFile>` rendered `disabled=""` unconditionally regardless of the expression's value — `InputFile` has no typed `Disabled` parameter (verified via reflection: only `OnChange`/`AdditionalAttributes`/`Element`), so Blazor's boolean-attribute omission doesn't apply. Disabling now happens on the label (the real interactive surface) instead.
  3. An unresolved actor at upload time was a bare `return` inside the `try` — the spinner just stopped with zero feedback. Every failure path now shows a message, and distinguishes client rejections (wrong type/size — the user's own input, `flow-inline-message-warning`) from server failures (unresolved actor / unexpected exception, `flow-inline-message-error`) — previously collapsed into one banner class that, additionally, **had no CSS definition anywhere in the codebase** (`.flow-inline-message-error` was used across EventDetail/PaymentDetail/here with zero color styling; fixed in `app.css`, benefits every caller).
  Also removed the redundant second upload indicator (the add-label's own `Uploading ? UploadingLabel : AddLabel` text swap) — the trailing spinner cell in the drum is the one upload indicator now.
