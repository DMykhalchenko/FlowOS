# AddressMapPicker — spec

| field | value |
|---|---|
| **Type** | `AddressMapPicker` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/AddressMapPicker.razor` (+ `.razor.css`, `wwwroot/js/address-map-picker.js`) |
| **Canon** | New instantiation of two existing primitives — the native-`<dialog>` bottom-sheet shell (`FlowUpload`'s crop step, #4146, `window.flowosDialog`) and the §4a bottom-action-dock footer geometry (equal keys, hairline divider, take-coloured confirm) — not a new dialog kind. See *Why this shape* below. |
| **Mockup** | none — a map surface has no static mockup worth drawing; the sheet chrome mirrors `FlowUpload`'s `.fu-sheet` (`docs/ui/components/FlowUpload/mockup.html` if present) |
| **Status** | new (#6506) |

## What it is

A trigger + bottom sheet that lets a person refine a free-text address with an actual point on a map:
drag a pin (or tap elsewhere on the map to move it), confirm, and the picked `GeoCoordinates` flow back
to the caller. The component itself does **not** touch the address text field; the caller decides. Since
#6566 `CreateVenuelessEventPage` proposes an address line for the picked point (Photon `/reverse`, server-side,
same third-party recipient as `/geo/suggest`), filling the field only when it is empty or still holds an earlier
suggestion/map pick — text the person typed is never overwritten. A failed lookup leaves the field unchanged.

**First map-picker in the codebase.** Grepped before writing this: the only prior map-shaped surface is
`StudioDirections.cs` (#3522/TRC-GOOGLE-MAPS-005), a plain `https://www.google.com/maps/dir/...` deep
link with no in-app map at all — chosen specifically because DEC-074 declined to buy the billed
server-side key Directions would need, and a deep link needs no CSP change (no fetch, no iframe, no
script). This component is a genuinely new surface, not an extension of that one.

## Why this shape (owner-scoped decisions, #6506)

Two decisions were made explicit before writing code, because both diverge from the *obvious* choice:

1. **Leaflet + OpenStreetMap tiles, not Google Maps JS.** Google's interactive "Dynamic Maps" load is
   billed per-load — the same billing category DEC-074 already declined for Directions. Leaflet is
   vendored under `wwwroot/lib/leaflet/` (see `NOTICE`) rather than loaded from a CDN, so the CSP
   `script-src` directive needs no change (stays `'self'`).
2. **Tiles are proxied through `/geo/tile/{z}/{x}/{y}` (`OsmTileProvider.cs`), never fetched by the
   browser from `tile.openstreetmap.org` directly.** `MediaCspImgSrcGuardTests` enforces ADR-0011 §3 —
   the CSP `img-src` directive stays `'self' data:` for media non-extractability — so a `<img>`/Leaflet
   tile layer cannot point at a third-party host at all, the same constraint `/geo/suggest` (#3537)
   already solved for address suggestions by proxying the call instead of widening CSP. `GeoSuggestionEndpoints.MapGeoSuggestionEndpoints`
   carries both routes now; the tile route gets its own `geo-tile` rate-limit policy (600/min per user,
   `SecurityExtensions.cs`) since a single map open fires a burst of tile requests, not one per keystroke.
   No server-side `OutputCache` on the tile route — `UseOutputCache()` runs before `UseAuthorization()`
   in `Program.cs`, so caching there would let a cached tile bypass auth/rate-limiting on every repeat
   hit; a long client-side `Cache-Control` header does the same job per-viewer without that gap.

## API

| parameter | type | notes |
|---|---|---|
| `Value` | `GeoCoordinates?` | The coordinate the sheet opens centred on (zoomed in on that point) when present; `null` centres on a Ukraine-wide default (Kyiv) rather than geocoding the caller's address text — that would be a second network round trip for a component whose only job is a pin drag. |
| `IconOnly` | `bool` | Render the trigger as a bare icon for a caller that seats it on the address line (#6650). Default `false` keeps the text trigger. |
| `ValueChanged` | `EventCallback<GeoCoordinates>` | Fires once, on confirm only. Cancel/close fires nothing — the caller's own `Value` is left exactly as it was. |
| `Address` | `string?` | D52-D1 (#10828): the host's address line, echoed read-only above the map as board `DeskAddressStep` draws it. |
| `ParentTitle` | `string?` | The «‹ …» on top of the step — the title of the panel the field stands in. Absent: no link. |
| `OnOpenStep` | `EventCallback` | A host that is itself a panel (or pane) takes the step into its own content from 1024 px: it swaps its content for an `AddressMapStep` inside a `PanelStepChrome` (as `SpaceAddressSheet` and `ClassPlaceDetail` do). Without it, or below 1024 px, the picker draws the step in a sheet of its own. |

No `OnCancel` — a caller that needs to know the sheet closed without a pick has nothing to react to;
its own state is simply unchanged.

## Behaviour

- **Trigger**: a take-coloured `location-pin` trigger acting on the address field it refines — proximity, the same placement rule §4c
  states for a viewer trigger. Two forms: the default text trigger (icon + label) as its own row, and, since #6650, **`IconOnly`** — a
  bare 44px icon button seated at the trailing edge of the address line itself through `FlowLineField`'s `Trailing` slot (the input reserves
  the room, so typed text never runs under it). `CreateVenuelessEventPage` uses the latter; the label survives as the button's
  `title`/`aria-label`.
- **A step of the panel, from 1024 px (D52-D1, #10828, board `DeskAddressStep`)**: «Обрати на мапі» is not a window over the panel — «‹ <the panel>» on top, the address line, the map with the pin, and the round keys «Назад · Обрати» in the plate at the panel's foot (`PanelStepChrome`; below 1024 px the same two keys are the shell dock's). The browser is asked once, at the tap (`js/viewport.js`, `DeskViewport`), whether there is a panel; where it cannot be asked the answer is «phone». A host that is a panel swaps its own content for the step; a page with no panel, and every viewport below 1024 px, get the same step in a `FlowSheet` of the picker's own (the bottom sheet on a phone, the panel on a desk — no longer a centred window). The map is `AddressMapStep`; the host reads the pin with `GetPositionAsync()` on «Обрати».
- **Opening (the sheet form)**: promotes a native `<dialog>` via `window.flowosDialog.show` (same mechanism as every other
  FlowOS dialog, #4529) after first paint (`await Task.Yield()`) so the map container has a real box to
  measure — Leaflet reads the container's size on init and renders a blank grey plate against one that
  has not painted yet.
- **Marker icon**: Leaflet's default marker images are served from `/lib/leaflet/images/` and the path is set
  explicitly (`L.Icon.Default.imagePath`) — auto-detection reads `leaflet.css`, which is injected just before
  the script and may not have applied yet (#6566).
- **Map**: Leaflet tile layer over `/geo/tile/{z}/{x}/{y}`, one draggable marker. Tapping elsewhere on the
  map also moves the pin — dragging precisely is harder than tapping on a touch device, so both paths
  exist.
- **Confirm**: reads the marker's current `LatLng` via JS interop, invokes `ValueChanged` with a
  `GeoCoordinates`, closes and disposes the map.
- **Cancel / close (swipe-down, a tap on the scrim, or the ghost key; Escape too, and from 640px a backdrop click — component-canon §4d, no ×)**: closes and disposes the map, invokes nothing.
- **Dispose**: `map.remove()` — Leaflet's own teardown, called before the JS handle itself is disposed, so
  no Leaflet internal timer/listener survives the sheet closing.

## Placement

Second consumer since #7060: the trailing pin on `StudioSettingsBody`'s single address line (`IconOnly`). There the confirmed point is stored together with its address (INV-TEN-005 — coordinates without a street are refused, so a pin whose address cannot be resolved and was not typed is not saved).

Reached from a trigger on the address field it refines — the line's trailing icon since #6650, a text row directly after the field before it (`CreateVenuelessEventPage`
today — see `docs/ui/pages/practitioner/events/new/spec.md`). No independent page placement of its own.
