# FlowAvatar — spec

| field | value |
|---|---|
| **Type** | `FlowAvatar` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowAvatar.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §7 — Avatar (nebula) · TRC-AVATAR-001 |
| **Vocabulary** | *(identity primitive)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | [`./mockup.html`](./mockup.html) (aura) |
| **Status** | ratified (smith) — soft-edged core, discipline colour NEBULA (filaments from behind core, depth); no ring, no backing |

**Design (reconciled #2468 — canon was stale, code is correct):** a **soft-edged core** (no ring, no backing disc) + serif initial + a **discipline nebula** behind it — colour weaves out from behind the core as smooth blurred filaments, no visible dots. **The 300° open arc / weighted discipline segments / head overlay geometry is dropped**, and so is the plain-ring-on-a-backing revision that briefly superseded it — both predate the current shipped design (`cbe6c00e`, #1902, 2026-07-02). The discipline-light **stays** and is the **same treatment everywhere**, including the profile-hero `Ambient` full-bleed variant.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `FirstLetter` | `string` | `?` | Centre initial + `aria-label` (non-`Ambient` mode). **EditorRequired**. |
| `ImageSrc` | `string?` | `null` | Optional photo, clipped into the core in place of the initial. |
| `Disciplines` | `IReadOnlyDictionary<string,double>` | `{}` | Element → weight (`wood`/`fire`/`earth`/`metal`/`water`). Empty ⇒ no aura at all — a neutral core + initial, no colour. |
| `Size` | `int` | `48` | Px. Uniform scale in geometry (the profile hero just passes a larger value) — but below `IconSizeThreshold` (~36px, #4006) the nebula degrades to the dominant discipline colour only with a reduced filament/haze count, since multi-colour filaments don't resolve at icon size and full complexity there is pure render cost. `Ambient` mode is exempt (never icon-sized). |
| `Practice` | `int` | `28` | ≈ accumulated events / mastery → nebula richness (base + additive per event × multipliers). Gates the aura in non-`Ambient` mode (`Practice > 0 && Disciplines.Count > 0`). |
| `Ambient` | `bool` | `false` | Background mode (profile hero, §7): aura only, no core/initial, fills the container full-bleed. Shows a base cloud from the discipline selection alone even at zero `Practice` (novice-faint → master-strong), not gated on it like the default core. |
| `Trust` | `double` | `0.75` | Довіра (0..1) → nebula saturation/brightness. Never rendered as a number. |
| `CorePortion` | `double` | `0.30` | #2812 — core (photo/initial) radius as a fraction of the avatar radius. Default `0.30` is the ratified §7 small core inside the nebula (everywhere). A larger value makes the photo fill the circle and the aura recede to an edge halo — a deliberate **profile-hero-only** deviation (`Profile.razor` passes `0.85`); the initial scales with the core. |

## Behaviour

- **Core:** a soft-edged circle — a radial gradient (`--paper-1`, opaque centre fading to transparent by ~78–100%) — no hard stroke, no ring, no backing disc. `Ambient` mode skips the core entirely (aura only).
- **Discipline nebula:** colour weaves out from behind the core as smooth blurred filaments (no visible dots), plus a faint front haze drifting over the core for depth. **Intensity ← `Practice`** (novice faint → master strong); **hue ← `Disciplines`** (dominant element by weight); **saturation ← `Trust`**. Deterministic per person (seed = name + disciplines) — the nebula is stable across renders, not re-randomized, and stable across process restarts since #4015 replaced the process-randomized `string.GetHashCode()` seed with a fixed FNV-1a fold. Because it is deterministic it is also **cached** (#4016): the procedural output is built once per distinct input set and reused, so a repeat render runs no RNG at all. The cache changes no pixel — see `docs/product/avatar-nebula-ring.md` → *Render cache* for the key, which is deliberately wider than the seed (it also carries the discipline **weights**, `Trust`, `CorePortion` and the `Ambient`/icon-size mode, or a hero and a feed row for the same person would collide). Same mechanism at every size and in every context — a card at a small `Size` is the same nebula, not a distinct miniature asset — **except that below ~36px (`IconSizeThreshold`, non-`Ambient`) it degrades to the dominant discipline colour only, fewer filaments, and no front haze** (#4006: full complexity was previously paid at every size regardless of pixels rendered, contradicting docs/product/avatar-nebula-ring.md's degradation intent).
- **Initial:** serif, `currentColor`, centred; scales with size. Skipped in `Ambient` mode.
- **Photo variant:** image fills the core in place of the initial; aura still behind. `#5444` put `loading="lazy" decoding="async"` on the SVG `<image>`, intending the same deferred-network-cost treatment as every other public-surface photo (e.g. the studio mark's own `<img loading="lazy">`) — **but `#5462` measured that this does nothing**: `loading` is an `<img>`/`<iframe>` attribute, and `<image>` is a different element that merely shares its name. Measured against a live dev server through raw CDP, both controls in the same run: an eager `<img>` fired immediately (control), an HTML `<img loading="lazy">` at the same 9000px offset was deferred (control — lazy genuinely works on the `<img>` this spec cites as precedent), and the SVG `<image>` carrying the identical attribute was requested immediately, same as the eager control. One engine (chromedp/headless-shell, Chromium), one run, 9000px offset. The attributes are **present, honoured by nothing yet** — kept as harmless future-proofing, not an active defer mechanism. The avatar's `x`/`y`/`width`/`height` are already fixed by `CorePortion` either way, so there is no layout shift to guard against regardless of when the image loads.
- `aria-label` = initial (non-`Ambient`) / `null` (`Ambient`, `role="presentation"` instead of `"img"`).

## Composition

- **Composes:** nothing (inline SVG).
- **Composed by:** `FlowFeedItem`/`FlowCard` (person accent circle), `Profile` hero (`Ambient`), CRM rows, anywhere a person appears.

## Discrepancies / backlog

- ~~**LIVE — canon §7 and the component disagree about the ring + backing (canon-rot sweep #2460).**~~ **RESOLVED (#2468).** Decision: the component was correct, canon was stale — the ring + frosted backing were deliberately dropped in the same session that ratified the current nebula-weaves-from-behind-the-core treatment (`src/Web/FlowOS.Web/Components/Shared/FlowAvatar.razor:1`, verified: 2026-07-12), 15 minutes before an unrelated same-day terminology-rename commit incidentally left canon's ring/backing text in place without re-affirming it — not a considered re-ratification. §7 rewritten to match the shipped design.
- ~~**Canon §7 update** — drop the "future nebula open ring" direction and the weighted-arc geometry; keep the discipline-light aura. Pending smith's mockup ratification. (#1884)~~ **RESOLVED** — the §7 update landed: canon now says the ring is a closed circle with "**no segmented arc**" and carries an explicit "**No nebula ring** … dropped (smith)" clause (canon-rot sweep #2460).
- ~~**Simplify the component:** strip the 300° arc / weighted-**segment** / head-overlay drawing; keep the `Disciplines` parameter (now driving aura hue); render the aura as a radial nebula instead. (#1884)~~ **RESOLVED** — `FlowAvatar.razor:14-76` is already the radial/filament nebula; no arc, no weighted segments, no head overlay remain, and `:83` still takes `Disciplines` (canon-rot sweep #2460).
- ~~**Size degradation missing** — `Build()` computed filament/haze counts purely from `Practice`, with zero reference to `Size`, so a 32px list-row avatar paid the same render cost (up to 160 filaments, 11 haze circles) as a 140px hero — contradicting docs/product/avatar-nebula-ring.md's own degradation intent (dominant-colour-only below ~36px) and this spec's prior "no threshold behaviour" line, which mis-generalized the "same mechanism, not a distinct asset" point into "no threshold at all." (#4006)~~ **RESOLVED** — spec + canon §7 amended to state the icon-size threshold explicitly; `FlowAvatar.razor` degrades below `IconSizeThreshold`.
