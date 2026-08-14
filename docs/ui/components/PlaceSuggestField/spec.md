# PlaceSuggestField — spec

| field | value |
|---|---|
| **Type** | `PlaceSuggestField` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/PlaceSuggestField.razor` (+ `.razor.css`) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 (line-field law) — wraps `FlowLineField`, adds no new control shape |
| **Mockup** | none — visually identical to `StudioSettingsBody`'s street-address row (`docs/ui/components/StudioSettingsBody/mockup.html`), which is where the suggestion menu's appearance is canon |
| **Status** | live (#3886) |

## What it is

A `FlowLineField` extended with the Places/Photon suggestion mechanism `StudioSettingsBody`'s street-address row shipped in #3519/#3529/#3537: same JS modules (`geo-suggest.js` / `places-autocomplete.js`), same server-side `/geo/suggest` proxy, same `Geo:SuggestionProvider` switch, same "accelerator, never a gate" rule — the field stays a plain line-field that saves whatever text it is given, suggestions or not.

**LOCALITY-ONLY, unlike the street row it was extracted from.** A city/location field has no house-number component to capture, so selecting a suggestion resolves and applies **only** the locality text — never a street, never coordinates. `StudioSettingsBody`'s own street-address row is **not** built on this component: it keeps its own hardened implementation (two-field fill + coordinate capture, `#3519`/`#3583`/`#2708`), because rebuilding working, security-reviewed production code onto a shared abstraction the day the abstraction is introduced is not this task's scope. This component exists for the **two locality-only call sites** that needed the same mechanism without that extra coupling:

- `StudioSettingsBody`'s city row (next to the street row, same form — #3886)
- `ProfileBioEditBody`'s location row (`/practitioner/profile/edit` → Основне — #3886)

## API

| parameter | type | notes |
|---|---|---|
| `Label` | `string` *(required)* | Passed straight to the inner `FlowLineField`. |
| `Name` | `string?` | Passed straight to the inner `FlowLineField`. |
| `Value` | `string` | The field's current text. |
| `ValueChanged` | `EventCallback<string>` | Fires on **every** commit — typed (on change/blur, matching `FlowLineField`) **and** on a suggestion pick. The component cannot tell the two apart and does not need to: it owns typing + suggestions only, **never a save**. `StudioSettingsBody` auto-saves per row (#2648) from this callback; `ProfileBioEditBody` batches into its contextual dock (§4a) instead. Neither save timing belongs in this component — both call sites drive their own from the same callback. |

No `OnLocalitySelected` or similar split callback — a locality-only field has nothing further for a caller to distinguish once the resolved text is in hand.

## Behaviour

- **Suggestion menu**: `.psf-menu` / `.psf-opt` rows, gated on `AutocompleteEnabled && suggestions.Count > 0` — same gating StudioSettingsBody's street row uses, so a disabled provider cannot render a menu even if suggestions reached the component some other way.
- **Resolution fallback chain**: on a pick, `resolved.Locality` → `resolved.Street` → the suggestion's own `Main` text → (if all empty) no-op, keeping whatever was already in the field. A locality-only field must never end up blank because a provider's response shape surprised it.
- **Attribution**: `Powered by Google` / `© Учасники OpenStreetMap`, same licensing rule as the street row (#3529) — `SharedResource.PlaceSuggest.PoweredByGoogle` / `.OpenStreetMapCredit`, generic keys usable from any resource scope (`AdminResource`, `PublicResource`) that embeds this component.
- **Import re-entrancy / untyped catch**: same two hardening rules as `StudioSettingsBody` (#3583, #2708/#3529) — a re-render arriving mid-import must not double-start the module, and a failed import must cost the menu, never the surface.

## Placement

No independent placement of its own — it renders wherever a caller drops it, in place of a plain `FlowLineField`, inside whatever layout (settings row, form line) that surface already uses. See `StudioSettingsBody/spec.md` and `../../pages/practitioner/profile/edit/spec.md` for the two call sites' own layout context.
