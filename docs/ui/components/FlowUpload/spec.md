# FlowUpload — spec

| field | value |
|---|---|
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowUpload.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 (controls) · §4a (editing surface) · §1 (touch + danger) |
| **Status** | spec-done (#2662) — **new component**; it did not exist, which is the whole point |
| **Replaces** | `Gallery`'s `.gallery-add-label` · `Profile`'s `.pf-av-input` · `VenuesPage`'s `.ven-photo-input` · `CreateSlotPage`'s `.cs-cover-*` |

## Why this exists

The owner said the photo-upload controls "are not styled everywhere". They are not — and they
**cannot be**, because until now **there was nothing for them to look like.**

Four surfaces each hand-rolled an uploader with its own class names and its own chrome: the gallery,
the avatar, the hall photo, the class cover. Four copies of one idea, drifting independently — and
each copy re-derived the same two traps from scratch:

- **`InputFile` has no working `disabled`** (#2487): `disabled="@(...)"` on it renders unconditionally,
  so the **`<label>` is the real interactive surface** and disabling must happen there.
- **A string parameter passed without `@` is a literal** (#2658): `Removing="_removing"` handed the
  Gallery the nine characters `_removing` instead of the field. `IsAddDisabled` is
  `Uploading || Removing is not null`, so «Додати фото» rendered **disabled from the day it shipped**.
  A practitioner could never add a photo. It compiled; every test passed; the button was simply dead.

A fifth copy would have re-derived them again. **One control, so the traps are solved once.**

## The law

1. **The trigger is a `<label for>`, never a bare `<InputFile>`.** The native input is the mechanism;
   the label is the control. Disabling, focus, and chrome all live on the label (#2487). The input is
   hidden via **`.fu ::deep .fu-input`** — `::deep` is REQUIRED and must not be removed (#2821): `<InputFile>`
   is a child component, so Blazor CSS isolation never stamps FlowUpload's `b-*` scope on the `<input>` it
   renders, and a plain scoped `.fu-input {}` matches nothing — the raw "Choose File" chrome then shows on
   every platform. #2662 removed the `::deep` believing FlowUpload "owning" the input was enough; it is not.
1a. **A surface may replace the trigger's CHROME, never the label (#2933).** `TriggerContent` renders
   *inside* the same `<label for>`, so `for`/`id`, focus, and the disabled rule stay exactly where law 1
   put them — only the visual changes. This exists because of the **avatar**, where the trigger is the
   photo itself rather than a text button. That difference was the stated reason the avatar kept a raw
   `<InputFile>` and so never inherited anything this control learned — including, most recently, the
   crop it needs *most*: a round mask over a rectangular photo is the one place where the app was already
   choosing which part of a face to show. A component that only serves surfaces shaped like its default
   chrome is not the one control; it is the first of four again. **A different affordance is not a reason
   to hand-roll — it is a parameter.**
2. **A trigger is a canon primary: no fill.** component-canon — *"no fills on primary controls"*. It is
   glowing TAKE-coloured text (`.flow-button-primary`'s clothes), never a solid plate. The gallery's
   was a filled green plate until #2662; that was the one loud, filled button in a product whose
   primaries never fill.
3. **The accept list is the server's allowlist, not `image/*`.** A picker that offers HEIC to a server
   that refuses it produces a raw error the user cannot act on (#2651).
4. **A size guard before the upload, not after.** The rejection must be a localized message, in place.
5. **State set:** idle · picking · **cropping** (#2933, when `CropShape` is set; #10157: while the picked photo is read and decoded the sheet shows the UploadUploading state - the stage under a veil, «Завантажую фото…», the framing keys and «Готово» off - until the script marks the stage ready) · uploading (with the
   preview reserving the final dimensions — zero layout shift) · error-with-retry · max-reached.
   **Never a spinner where the image will be.**
   **After a pick the person always sees the work or the failure, never silence (D52-U1, owner 11.11, #10169).**
   The script writes the state on the control (`data-pick`: `opening` / `failed`) the moment a file is chosen,
   before the circuit has heard of it: «Завантажую фото…» while the crop sheet opens, then - when no file was
   found, the sheet could not be drawn, the photo cannot be read or decoded, or nothing answered in time - the
   failure line «Не вдалося відкрити фото. Спробуйте інше.» with the trigger beside it to choose another. The
   empty sheet is closed, never left open and never closed without a word: a silent "fall back to closed" is a
   defect. The two lines are `FlowUploadStatus`; a surface with a status row above its content (both galleries)
   renders it there inside an element marked `data-fu-host` and passes `StatusInHost`.
6. **Touch:** trigger ≥ 44 × 44 px hit area.
7. **The crop exists so the person can POSITION what is visible (#2933)** — it is a framing control, not
   a compression one. Every surface renders into a fixed frame (a round avatar, a wide cover), so part of
   any photo is cut off; until now the app chose which part, silently, and a face could land outside the
   circle with no way to say otherwise. The crop hands that choice back.
   Destructive, and before the bytes travel: only the framed area is uploaded and the original is never
   stored. Smaller bytes are a **consequence** of framing, never the aim — a person who crops to fix a
   composition is not trying to save kilobytes. Chosen over a non-destructive
   focal-point/crop-region because it matches what was asked — *«перед добавлением»* — and needs no domain
   field, no migration, and no per-surface render change: a stored crop-region would have required every
   surface that renders the image to honour it, which is five places to forget. (Priced when #3072
   reopened the question: **nine**, across four modules and four migrations — the estimate was low, and
   the conclusion holds.)
   - **The frame is FIXED and the photo moves behind it (#3072)** — the person does *not* draw a
     rectangle over the photo. The stage *is* the destination frame, in the destination's aspect, and the
     photo pans and scales underneath it. The first shipped version had it the other way round, and the
     inversion defeated the whole point of the control: whatever rectangle you drew *became* the image, so
     marking a face — a small rectangle — produced a small image that the render frame then blew up.
     Indicating focus and zooming in were **the same gesture**, and the tighter you framed the more the
     result was magnified. A framing control whose precision costs resolution is not a framing control.
   - **The default scale is `cover`, and it is the minimum** — on open, the photo is at the largest size
     that still fills the frame, i.e. the *most* of it that the destination can show. So the default is
     always "your photo, minimally cut", panning at that scale changes **only** which part is in focus and
     magnifies nothing, and any zoom is a separate, deliberate act. Scale can never go below `cover`
     (a gap inside the frame is not a picture) and never above 1:1 of the source pixels — **the crop
     never upscales**, because inventing pixels is not something the person asked for.
   - **`MaxBytes` is checked on the CROPPED output, not the pick** — because the cropped bytes are the
     ones that will be sent. A side effect worth naming: a photo too large to upload whole may now go
     through once framed, which is a gain, but it is not the reason the crop exists.
   - **Re-encode stays inside the `Accept` allowlist.** A canvas that re-encodes to something the server
     refuses reproduces #2651 one layer further in, where it is harder to see.
   - **No external cropper library and no inline `style`/`on*`** — CSP (`script-src 'self'`,
     `style-src 'self'`) silently drops both (#602). Interaction is delegated listeners in
     `wwwroot/js/photo-crop.js`; the chrome is a scoped `.razor.css`.
   - **On a phone the editor is a bottom sheet, not a dialog** (§1), with the confirm key in the thumb
     zone — cropping is a two-handed gesture and the decision that follows it must not be at the top.
   - **It is a `FlowSheet` (component-canon §4d, #6851) — and that is not a stylistic choice either.**
     It was a native `<dialog>` promoted with `showModal()` (#4146), which fixed a real defect: as a `<div>`
     at `z-index: 40` the sheet was re-based to **2** inside the avatar's `.pf-hero` (`position: sticky;
     z-index: 2`) and painted under the nav-dock — `elementFromPoint` at the centre of BOTH crop keys
     returned the dock, so cropping could be neither confirmed nor cancelled. The top layer cured it, and
     cost the thing §4d needs: a modal `<dialog>` covers the dock, so it could not leave the dock reachable,
     and Escape had to be suppressed so the element could not close behind `_cropping`'s back.
     `FlowSheet` is drawn by the shell-root host, **below the dock, outside every caller's stacking
     context**, so the trap #4146 fixed cannot recur and the sheet closes by the same means as every other:
     swipe-down, the scrim tap and Escape. **Do not "fix" a trapped overlay by raising
     its `z-index`** — it cannot work, and it reads as though it did (`component-canon.md` §6b says the same
     thing one floor up). The sheet has **one body key — the confirm**; the ghost «Скасувати» is gone
     (§4d forbids a body close key), and `CancelLabel` with it. The photo is painted from the sheet's
     `OnOpened`, once the host has drawn the stage, because the stage must have a box for `flowosCrop.begin`
     to place the photo.
   - **The zoom control is a canon §2 slider, not a tinted native range (#3418).** Line track
     (`--line-1`) + take fill + take handle, the shape `.ven-slider` already implements — with a 4px rail
     inside a 44px touch target (§1/§6), so the WebKit thumb carries an explicit `margin-top` to sit
     centred on the rail. It previously set only `accent-color`, which leaves the **OS control wearing our
     colour**: iOS drew its own thick rail and bubble thumb, Android its material thumb, so the two
     sliders in the product did not look like the same product. This spec was silent on the control's
     appearance, which is how that survived — the defect was found by the enumerating guard in #3389,
     not by anyone reporting it.

## Parameters

| parameter | type | note |
|---|---|---|
| `OnUpload` | `EventCallback<InputFileChangeEventArgs>` | the file arrived |
| `Accept` | `string` | mirrors the server allowlist (§3 above) |
| `MaxBytes` | `long` | guarded client-side; rejection is localized |
| `Label` | `string` | the trigger's text |
| `Disabled` | `bool` | **one** flag. Callers pass their own busy state; the control does not infer it from a nullable string, which is how #2658 happened |
| `Preview` | `string?` | data-URI or media URL shown at final dimensions |
| `Error` | `string?` | rendered in place, with a retry affordance |
| `CropShape` | `CropShape?` (#2933) | **null = today's behaviour, unchanged.** `Square` = 1:1 with a round mask (avatar) · `Wide` = 16:9 (class cover, hall) · `Portrait` = 3:4 with a grid of thirds (the gallery cover, #9377, boards GalleryEditCrop, DeskGalleryEditCrop) · `Story` = 9:16 with the same grid (the picture for a story, #14115, board EventStoryPhoto) · `Free` = unconstrained (gallery). Opt-in on purpose: three surfaces already call this control, and a crop step that arrived by default would change all of them at once |
| `OnCropped` | `EventCallback<CroppedImage>` (#2933) | the cropped bytes + content type. Fires **instead of** `OnUpload` when `CropShape` is set |
| `KeepAs` / `OnKept` | `string?` / `EventCallback` (#14115) | the framed photo stays in the browser under this name (`flowosCrop.kept`, freed by `flowosCrop.drop`) for a picture drawn there; its bytes never come to the server. `OnKept` is raised **instead of** `OnCropped` and must be wired |
| `OnTooLarge` | `EventCallback<long>` | the pick (or the crop) exceeded `MaxBytes`. The control reports the fact; the surface owns the wording. **The editor closes first, always** (#3033) |
| `OnUnsupported` | `EventCallback` (#2933) | the browser could not decode the picked file — a type forced past `Accept`, or a corrupt image. Same contract as `OnTooLarge` |
| `TriggerContent` | `RenderFragment?` (#2933) | replaces the `+ label` chrome **inside** the same `<label for>`. Set by the avatar, whose trigger is the photo. Null = the text trigger |
| `TriggerClass` | `string?` (#2933) | the class on that label when `TriggerContent` is set, so the surface owns the trigger's shape. Reach it from the caller's scoped CSS with `::deep` — it is rendered by *this* component, so a plain scoped rule matches nothing (#2821) |

### Crop controls (#9156, boards `UploadCrop*` and `DeskUploadCrop*`)

- **Rotate and flip.** «Повернути» turns the photo 90° counter-clockwise, «Віддзеркалити» mirrors it left to right. Both are applied to the output bytes, and the frame stays where it is.
- **Free frame.** `CropShape.Free` has an adjustable frame (drag a corner) and four ratio presets: Вільно, 1:1, 4:3, 16:9. `Square`, `Wide`, `Portrait` and `Story` keep their fixed ratio and show no presets.
- **Cover mode** (`CoverMode`, only with `Free`; D52-G1, D52-X34, DEC-424; boards `CoverFocus`, `SpaceCoverFocus`, `DeskSpaceCoverFocus`). The cover of a gallery (its first photo) opens the SAME screen as every photo, and adds a point and «Обкладинка · як побачать». A tap on the photo (a touch that does not move) puts the point — a ring on the stage; Alt + arrow moves it from the keyboard. Both shapes, the tall hero and the 1.91:1 strip, are repainted from the framed photo and cut around the point. `OnCropped` receives `CroppedImage.FocusX/FocusY` (0…1 of the framed photo); a caller writes them with the first photo (`ICoverFocusClient`). A photo that is not the cover passes `CoverMode=false`: no ring, no previews, no point.
- **Where the crop screen sits (D52-D1, D52-X33).** It is a `FlowSheet` like every other: a bottom sheet on a phone and, from 1024 px, the right-hand side panel — never a centred window over a scrim, so the page behind stays in sight and a panel that was open under it is taken off the screen until it closes (boards `DeskSpaceCoverFocus`, `DeskUploadCrop*`: a sub-step of the panel, keys «Скасувати · Готово» at its foot). `FlowUpload` is no longer on the centred-window list of `FlowSheetPresentationGuardTests`.
- **Editing a stored photo** (`OpenForEditAsync(src, name)`, D52-X34). The screen opens on a photo already stored (an address of this site, read through `fetch`, so the canvas is not tainted) instead of a picked file; the result arrives through `OnCropped` like a new photo. `GalleryEditor` opens it from a tap on a tile, the cover included.
- **Share images** (`OgImagePicker`) use `CropShape.Wide`: the page's share image is cropped through this screen, never uploaded as picked.
- **Zoom.** The slider stays. A two-finger pinch and the mouse wheel change the same scale. The arrow keys move the photo, plus and minus zoom it; the controls carry aria labels.
- **Phone** is the sheet with the one dock key «Готово». **1440 px** is a dialog with «Скасувати» and «Готово» inside the panel (no floating dock).
- The arithmetic is pure functions in `crop-geometry.js`; only the cropped bytes cross the wire, as before.

### Why cropping needs its own callback

`OnUpload` hands the caller an `InputFileChangeEventArgs` — the *picked file*. After a crop there is no
such file: the bytes are a canvas re-encode that never existed on disk, and fabricating an
`InputFileChangeEventArgs` around them would be a lie the type system would help us tell.

So the crop path raises `OnCropped(CroppedImage)` and `OnUpload` keeps its meaning exactly. That also
makes the opt-in real rather than nominal: a caller that does not set `CropShape` cannot accidentally
receive cropped bytes, and a caller that does set it **must** handle the new callback — the compiler says
so, rather than a picked file silently arriving with different content than the person chose.

`Disabled` is a `bool` on purpose. The Gallery's `Removing`-as-`string?` is exactly what let a literal
silently mean "disabled forever" — a bool cannot be handed a field name and stay true.

## Members (the five surfaces)

| surface | what it uploads | max | accept | crop |
|---|---|---|---|---|
| `Gallery` | practitioner gallery photo (≤ 12) | 5 MB | jpeg · png · webp | `Free` |
| `Profile` | avatar (trigger = the photo, via `TriggerContent`) | 5 MB | jpeg · png · webp | `Square` |
| `VenuesPage` | hall photo | 5 MB | jpeg · png · webp | `Wide` |
| `CreateProductPage` | product image | 5 MB | jpeg · png · webp | `Wide` |
| `CreateSlotPage` | class cover (#2095) | 5 MB | jpeg · png · webp | — (not yet migrated) |
| `OgImagePicker` (#4846) | content-page OG/share image | 5 MB | jpeg · png · webp | — (aspect varies by the reading platform; not a fixed frame) |

Any surface that needs different limits states them here rather than styling its own control.

## Discrepancies

- **One hand-rolled uploader is still in the tree**: `CreateSlotPage`'s class cover, held for #2651. A
  guard (`UploadControlGuardTests`) fails the build on a raw `<InputFile>` outside this component, so a
  new copy cannot be written, and its allowlist only ever shrinks.
- **The avatar was on that allowlist for a reason that turned out to be a defect** (#2933). "The image IS
  the trigger — a different affordance, not a copy" was true, and it still licensed a second uploader
  that inherited none of this control's fixes for two issues running. `TriggerContent` (law 1a) dissolves
  it. If a surface's shape is again offered as a reason to hand-roll, the answer is a parameter.
