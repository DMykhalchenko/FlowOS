# Icon adapter — semantic names → Solar (embedded JSON registry)

> **Superseded (#7549, D33-I4 / DEC-300).** The Solar adapter was empty — every glyph is drawn inline in `FlowIcon` — so
> `IIconRegistry`, `IconRegistry`, `SolarIcon` and the embedded `icon-registry.solar.reference.json` were removed. The
> text below is the history of that decision, not the current design: `FlowIcon` has one source, its own `@switch`.


Trace ID: TRC-ICON-ADAPTER-001
Status: CONFIRMED (owner 2026-06-19). How icons are sourced and rendered. Icon set = **Solar** (MIT,
bold-duotone), chosen over Phosphor (warmer, rounder, rhymes with washi; one set, no hybrid). Access
via a **thin adapter** so usage sites are decoupled from the concrete set. Reference payload:
`docs/ui/icon-registry.solar.reference.json`. Related: TRC-SHELL-001, TRC-AVATAR-001 (person
avatar is NOT from this set — it is the nebula ring).

---

## Why an adapter (not direct icon names in markup)

Usage sites ask for an icon by **semantic name** (`feed`, `calendar`, `profile`, `class`, `payment`,
`students`, `bell`, `search`, `settings`) — never by the Solar glyph name. The adapter maps semantic →
glyph. Swapping the set, or overriding a single glyph later, is a change in ONE place (the registry),
touching no call sites. Load-bearing boundary (isolates an external dependency), not surplus
abstraction — passes the rule-№6 / Occam-both-ways test because removing it would scatter a third-party
coupling across the UI.

## Source & licence

- Solar, `@iconify-json/solar` (Iconify), **MIT**. Style: **bold-duotone**.
- Duotone glyphs use `fill="currentColor"` + `opacity` on the secondary layer → setting CSS `color:`
  colours both layers correctly. Verified. Default viewBox `0 0 24 24`.

## Storage: embedded resource (owner)

The registry is a JSON **embedded resource** compiled into the assembly (NOT `wwwroot`, NOT
`appsettings`/IConfiguration — it is content, not app configuration, and not a runtime file).
Rationale: offline-safe for the PWA, atomic with the build, no runtime CDN/file dependency, safe on
weak Android. Cost: adding/swapping an icon requires a rebuild — acceptable. No runtime Iconify fetch
(rejected — external runtime dependency, breaks offline).

## Registry shape

`{ "_meta": {...}, "icons": { "<semantic>": { "solar": "<glyph-name>", "viewBox": "...", "body": "<svg inner>" } } }`
Only the icons actually used are included, not the whole Solar set (~8 KB). The reference file
`docs/ui/icon-registry.solar.reference.json` is the ready-to-embed payload (path data already
extracted, so no need to re-pull from npm).

## Component

`FlowIcon` (Shared): params `Name` (semantic), `Size` (px, default ~20), optional `Class`/`Color`
(applied as CSS `color:` so duotone cascades). Renders inline `<svg viewBox width/height
style="color:…">{body}</svg>`. Inline (not `<img>`/CDN) so `currentColor` works and there is no extra
HTTP request. Unknown name → render nothing (or dev-only placeholder) + log; never throw in the UI.

## Registry service

`IIconRegistry` / `IconRegistry`: loads the embedded JSON once (cached), exposes
`bool TryGet(string name, out IconGlyph glyph)`. `IconGlyph` = (ViewBox, Body). Pure lookup, no logic.
Registered in `Program.cs` (`AddSingleton`); Web composition root.

## Two icon SHAPES remain distinct (from TRC-SHELL-001)
- **Person** = nebula ring (TRC-AVATAR-001) — generated, NOT from this set.
- **Feed-type / nav** = Solar glyph via `FlowIcon`, in a **squircle** thin-contour for type icons,
  bare in the nav-dock.

## CODE / IMPLEMENTATION FLAGS
1. `FlowIcon` renders INLINE svg with `currentColor`; never `<img src>`/CDN. Size + colour via params.
2. `IIconRegistry` loads the embedded JSON once, caches, `TryGet` lookup; no logic beyond lookup.
3. Registry = embedded resource (not wwwroot, not appsettings). Reference payload at
   `docs/ui/icon-registry.solar.reference.json`.
4. Call sites use SEMANTIC names only. Set/glyph swap = registry edit, no call-site change.
5. Only include used icons; adding one = add to registry + rebuild.
6. Person avatar (nebula) is separate; do not route it through FlowIcon.

## Status
Confirmed. Solar via embedded JSON registry behind `FlowIcon` + `IIconRegistry`. No hybrid; swap-ready.

## Future direction — custom washi icon set (kamon/crest), post-MVP
The adapter exists precisely so the set can be swapped without touching call sites. Decided
direction for LATER: replace Solar glyphs with a **custom washi set in the kamon/crest style**
(silhouette inside a thin ring), keeping the SAME `FlowIcon` + `IIconRegistry` + embedded-JSON
mechanism — only the registry payload changes (Solar paths → hand-drawn washi paths). Solar stays
for the MVP (ready, fast); the custom set is a meta goal, not blocking.
Rationale for kamon/crest: it rhymes with the existing visual language — the nebula avatar
(letter-silhouette in an open ring, TRC-AVATAR-001) and the type squircle (icon in a thin
contour). So the custom set is a continuation of the language, not a new one. Style reference:
the `washi-icon-style-options` mockup (style 4 of 5, retired). When built, draw the full
semantic set (feed/calendar/profile/class/payment/students/bell/search/settings) in that one style,
light + dark, at 24/20/16px, and load it into the registry under the same semantic names.
