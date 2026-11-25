# GalleryEditor — the one gallery of a practitioner and of a space

Trace ID: N/A (#11406; D52-P7, D52-G1, D52-X33, D52-X34, D52-X35, DEC-424)

One component, two hosts. Before it, `ProfileGalleryEditBody` (practitioner) and `SpaceGallerySheet` (space) each held the same ~150 lines and had drifted: one cropped the cover as a portrait, the other as a 16:9 rectangle in a centred window. Boards: `GalleryEdit`, `GalleryEditDrag`, `GalleryEditEmpty`, `CoverFocus`, `SpaceGallery`, `SpaceCoverFocus`, `DeskGalleryEdit`, `DeskSpaceGallery`, `DeskSpaceCoverFocus`.

## What it is

- The count line, the messages (D52-U1: a client rejection is a warning, a server failure an error with its short code), the tile grid (`GalleryTileGrid`: 3:4 tiles, the first with ★ is the cover, ✕ «Прибрати», a handle, drag), the «Додати» tile that says the limits **before** a file is chosen, and the hints.
- A **tap on any photo** — the cover included, and also when the gallery is full and the «Додати» tile is gone — opens it on the crop screen (`FlowUpload.OpenForEditAsync`). The cover's screen is the same screen plus the point and «Обкладинка · як побачать» (`FlowUpload` cover mode).
- It owns the **working copy**: a removal and the order are staged and written by `CommitAsync` (removals, then the new order, then the cover's point). A **new** photo is written the moment its crop is confirmed. An **edited** photo is a new photo in the old tile's place: added, it takes the old index, the old one is removed with the staged removals; on a full gallery the old one is removed first so the edit is not refused as a thirteenth.
- It does **not** own the head, the keys or where it sits. A host gives it a `GalleryEditorSource` (add, remove, reorder, set cover focus; each answers with what the server then holds) built by `GalleryEditorSources.ForPractitioner` / `ForSpace`, and draws its own keys from `CanSave` / `OnStateChanged`.

## The cover's point (DEC-424)

`CoverFocus` (x, y in 0…1) lives on `PractitionerProfile` and `Tenant`, not on the photo. It is written with the first photo, or after the reorder when an edited photo becomes the first (a reorder that changes the first photo resets the point to the centre — hence the order). A photo that is not the cover has no point.

## Hosts

| Host | Chrome | Source |
|---|---|---|
| `ProfileGalleryEditBody` | head, ✕ on the panel from 768 px, dock keys «Скасувати» / «Зберегти» | the actor's four writes (`IPractitionerClient`, `ICoverFocusClient`) |
| `SpaceGallerySheet` | `SpaceFieldSheet` (sheet, a panel from 1024 px) | the tenant's four writes (`IStudioSettingsClient`, `ICoverFocusClient`) |
