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

**LOCALITY-ONLY, unlike the street row it was extracted from.** A city/location field has no house-number component to capture, so selecting a suggestion resolves and applies **only** the locality text — never a street, never coordinates. `StudioSettingsBody`'s own street-address row is **not** built on this component: it keeps its own hardened implementation (two-field fill + coordinate capture, `#3519`/`#3583`/`#2708`), because rebuilding working, security-reviewed production code onto a shared abstraction the day the abstraction is introduced is not this task's scope. This component exists for the **two locality-only call sites** that need the same mechanism without that extra coupling:

- `StudioSettingsBody`'s city row (next to the street row, same form — #3886)
- `PersonalInfoSettingsBody`'s city row (`/…/settings` → «Особисті дані», every role — #5602)

**The set of call sites moved twice, and the second move is the reason there is only one now.** #3886
originally shipped two (`StudioSettingsBody`, `ProfileBioEditBody`'s `/practitioner/profile/edit` →
Основне row), then #4081 added a third — `Profile`'s drum-less inline hero editor on the student's own
`/me/profile` — which had been invisible to #3886's own audit (a grep of `FlowLineField` label text
matched nothing, because that editor was not a `FlowLineField` at all, a raw `<input
class="pf-loc-input">`; **a search keyed on the canonical control cannot find the field that never
adopted it**). #5602 then retired both the `ProfileBioEditBody` row and the `Profile` hero editor
outright and replaced both with the one row above: a person's city edits in exactly one place, for
every role, never on a profile-scoped surface. Net two call sites, same count as #3886 shipped, but not
the same two — a location-field sweep still must grep for the *concept*
(`location`/`city`/`місто`/`локац`) rather than trust this list to be exhaustive on its own.

## API

| parameter | type | notes |
|---|---|---|
| `Label` | `string` *(required)* | Passed straight to the inner `FlowLineField`. |
| `Name` | `string?` | Passed straight to the inner `FlowLineField`. |
| `Value` | `string` | The field's current text. |
| `ValueChanged` | `EventCallback<string>` | Fires on **every** commit — typed (on change/blur, matching `FlowLineField`) **and** on a suggestion pick. The component cannot tell the two apart and does not need to: it owns typing + suggestions only, **never a save**. Both current call sites auto-save per row from this callback (`StudioSettingsBody` since #2648, `PersonalInfoSettingsBody` since #5602) — the save timing does not belong in this component, each caller drives its own from the same callback. |

| `InputAttributes` | captured unmatched | #4081 — any other attribute is splatted onto the **input element itself** (via `FlowLineField`'s own `AdditionalAttributes`), so a caller can attach `maxlength`, `oninput`, `onkeydown`, `autocomplete`… to the real control rather than to a wrapper. |

No `OnLocalitySelected` or similar split callback — a locality-only field has nothing further for a caller to distinguish once the resolved text is in hand.

### Why `InputAttributes` exists, and why a wrapper is not a substitute (#4081)

Both halves were live defects on the student profile before this parameter existed, and both are invisible in a component test that does not reproduce the browser's event order.

- **`ValueChanged` alone cannot implement Enter-to-save.** `FlowLineField` binds on `change` — deliberately, since per-keystroke round-trips on Blazor Server reset the box to a lagging parent value and drop characters. But a bare text input **outside a `<form>` fires no `change` on Enter at all**. Measured in Chrome 151 on the live page: `keydown:Enter → keyup:Enter → change`, with `change` arriving **last**, after the key handler has already run — so neither `keydown` nor `keyup` can read a draft fed only by `ValueChanged`. It holds whatever was last committed: the empty string on a first entry, or the **previous** city when changing one — which saves and closes, showing the person their old value with no error. A caller needing the live text attaches `oninput` here.
- **The safety rule that comes with it:** keep that live text in a field you do **not** feed back into `Value`. `Value` must stay the value the field was *opened with*, so the parameter never changes mid-typing and no re-render can reset the box — that is what makes `oninput` tracking safe rather than a re-introduction of the hazard `FlowLineField` avoids.
- **A key handler on a wrapper also catches the menu.** `.psf-opt` and `.psf-backdrop` are inside this component, so a caller's `onkeydown` on an ancestor `div` fires for keydowns bubbling out of the **suggestion rows** — Enter on a focused suggestion runs the caller's save and tears the surface down before the option's own activation can apply the locality, making suggestions unpickable by keyboard. Bound through `InputAttributes` it fires only for the input.

## Behaviour

- **Suggestion menu**: `.psf-menu` / `.psf-opt` rows, gated on `AutocompleteEnabled && suggestions.Count > 0` — same gating StudioSettingsBody's street row uses, so a disabled provider cannot render a menu even if suggestions reached the component some other way.
- **Resolution fallback chain**: on a pick, `resolved.Locality` → `resolved.Street` → the suggestion's own `Main` text → (if all empty) no-op, keeping whatever was already in the field. A locality-only field must never end up blank because a provider's response shape surprised it.
- **Attribution**: `Powered by Google` / `© Учасники OpenStreetMap`, same licensing rule as the street row (#3529) — `SharedResource.PlaceSuggest.PoweredByGoogle` / `.OpenStreetMapCredit`, generic keys usable from any resource scope (`AdminResource`, `PublicResource`) that embeds this component.
- **Import re-entrancy / untyped catch**: same two hardening rules as `StudioSettingsBody` (#3583, #2708/#3529) — a re-render arriving mid-import must not double-start the module, and a failed import must cost the menu, never the surface.

## Placement

No independent placement of its own — it renders wherever a caller drops it, in place of a plain `FlowLineField`, inside whatever layout (settings row, form line) that surface already uses. See `StudioSettingsBody/spec.md` and `PersonalInfoSettingsBody/spec.md` for the two call sites' own layout context.

**Escape does not close the menu** — the only dismiss path is a `.psf-backdrop` click, at all three call sites. On `Profile` that means Escape (the conventional close-the-menu key) reaches the caller and cancels the whole editor, discarding the typed text along with the menu. Noted rather than fixed in #4081: the fix belongs here, once, for every call site — not in one caller.

**One thing a caller outside a form must supply: a stacking floor.** `.psf-menu` is `position: absolute; z-index: 5` — but `z-index` only ranks against siblings *inside the nearest stacking context*, so the number is worth nothing if the caller's own wrapper is itself z-indexed low. *(Historical case, retired with the call site: the `Profile` hero's own inline editor had exactly this problem — `.pf-loc-edit` sat at `z-index: 1`, tied with the `.pf-bio` block below it, which would paint over an open menu — and `Profile.razor.css` carried a dedicated fix at the CSS site. #5602 removed that editor along with the fix; noted here as the reason a future caller dropping this into anything but a plain settings/form row should re-check this, not because it applies to either current call site.)*
