# Design Tokens

Trace IDs: TRC-DESIGN-SYSTEM-001 · TRC-UI-CONTROLS-001
Related: #1534

Single authoritative reference for FlowOS CSS custom property tokens. **Source of truth is `src/Web/FlowOS.Web.UI/wwwroot/css/radzen-theme.css` `:root` / `[data-theme]` blocks** — the values there win if this doc drifts. Update this doc in the same PR when tokens change.

Supersedes the token sections of `design-policy.md` and `docs/product/design-concept.md`. The semantic-alias names (`--color-surface-*`, `--color-text-*`, etc.) defined in `design-policy.md` are still valid but map onto the primitive tokens below.

---

## The washi (和紙) system — light theme

### Surface — paper tones

| Token | Value | Intent |
|---|---|---|
| `--paper` | `#e8ddc8` | Page background — quiet warm stone |
| `--paper-1` | `#eee5d3` | Raised surfaces — cards, panels, dock plate |
| `--paper-2` | `#f3ecdd` | Overlay surfaces — tooltips, popovers |
| `--paper-deep` | `#dccdb2` | Sidebar, recessed containers |

> **Tone ladder** (darkest → lightest): `--paper-deep → --paper → --paper-1 → --paper-2`. Zone separation is always a step on this ladder — never a border or shadow.

### Sumi ink — text scale

| Token | Value | Intent | Contrast on `--paper` (light / dark) |
|---|---|---|---|
| `--sumi` | `#2a2620` | Primary text — near-black warm | 11.18 / 13.94 |
| `--sumi-2` | `#574f43` | Secondary text | 5.99 / 7.25 |
| `--sumi-3` | `#6a6153` | **Muted text** — sub-lines, field labels, metadata, eyebrows, placeholders | 4.53 / 5.75 |
| `--sumi-4` | `#b3a68d` | **Not a text colour.** Hairline glyphs, disabled controls, decorative marks | 1.78 / 2.04 |

> **Three rungs carry text; the fourth does not (#3571).** `--sumi`, `--sumi-2` and `--sumi-3` clear
> WCAG AA 4.5:1 against every paper surface (`--paper` … `--paper-3`) in **both** themes. `--sumi-4` is
> 1.78:1 in light — it clears nothing, not even the 3:1 UI-component floor, so it is legitimate only on
> a **disabled** control (explicitly exempt from WCAG 1.4.3) or on a glyph that carries no information
> and is `aria-hidden`. Muted informational text is `--sumi-3`; when the muted step must read quieter
> still, take it from **size and weight**, never from a colour the reader cannot resolve.
>
> `--sumi-3` was `#897e6c` (2.96:1 light, 3.78:1 dark) until #3571, and was the app's default muted body
> ink in ~1800 call sites. Retuning the token fixed all of them at once; the ladder's muted step is
> correspondingly closer to `--sumi-2` than it used to be, which is the intended trade.
>
> **A row-level `opacity` composites every ink beneath it** and is the one way to break this rule while
> using only compliant tokens: on `/platform/legal` a superseded row combined `--sumi-4` with
> `opacity: .78` and measured **1.55:1** (#3553). De-emphasise a row by choosing a quieter *token*, not
> by dimming the row. `InkContrastGuardTests` checks the token values and the call sites statically; it
> cannot see a composited opacity — only a live CDP reading can.

### Hairline borders

| Token | Value | Intent |
|---|---|---|
| `--line` | `rgba(42,38,32,.10)` | Default separator (very quiet) |
| `--line-1` | `rgba(42,38,32,.18)` | Control border, slightly stronger |
| `--line-soft` | `rgba(42,38,32,.12)` | Soft separator mid-range |

### Scrollbar (D47-S1, DEC-350)

| Token | Light | Dark | Intent |
|---|---|---|---|
| `--scroll-thumb` | `rgba(42,38,32,.26)` | `rgba(235,226,207,.32)` | The thumb at rest — ink, not the brand green |
| `--scroll-thumb-hover` | `rgba(42,38,32,.45)` | `rgba(235,226,207,.45)` | The thumb while the pointer is over the scroller |
| `--scroll-track` | `transparent` | `transparent` | The track is never drawn: the bar sits on the content |

> One declaration, in `app.css` (the universal rule, `hover: hover` and `pointer: fine` only — on a phone the bar is the system's, and under `forced-colors` the system colours apply). A `.razor.css` does not re-declare `scrollbar-color`, and a `scrollbar-width` other than `none` (an opt-out) is a defect: `ScrollbarDeclarationGuardTests`. The 6 → 10 px widening is the WebKit branch's; where the standard `scrollbar-width: thin` applies (Chromium ≥ 121, Firefox) the engine draws its own width.

### Interaction

| Token | Value | Intent |
|---|---|---|
| `--key-press` | `rgba(42,38,32,.07)` | Button press feedback — tonal inward shift |
| `--focus-ring` | `2px solid var(--sumi)` | **The one focus ring (D41-F1, DEC-333).** 2 px in the colour of the text, used as `outline: var(--focus-ring)` on `:focus-visible` only — never on a mouse click or touch, and **not on a text field**, whose 2 px `take` line is its focus indicator (D41-F1a). Declared in both theme blocks, so a themed subtree resolves its own `--sumi`. |
| `--focus-ring-offset` | `2px` | Ring offset outside a control — `outline-offset: var(--focus-ring-offset)` |
| `--focus-ring-inset` | `-2px` | Ring offset inside rows, where an outer ring would be clipped or collide with a neighbour — `outline-offset: var(--focus-ring-inset)` |

> No rule writes its own `outline: 2px solid …` any more (#7612): a ring is `--focus-ring` or it is a defect. `outline: none` is allowed only together with a visible replacement for the focus state.

### State tokens — hover, press, disabled, busy, the field line (D41 §1a)

Values read off the boards W25-01/02 and recorded in `decisions-D41-states-focus-a11y.md` §1a (owner, 2026-10-14). Declared in both theme blocks of `radzen-theme.css`. **Consumers so far:** every row, key and chip hover and press that used to read `--key-press` (`--state-hover` / `--state-press`, #8473); every other component adopts them as it is rebuilt on the shared parts (E3), so for the rest a token here is a contract, not yet a style.

| Token | Light | Dark | Where |
|---|---|---|---|
| `--take-hover` | `#4f6a33` | `#afc98d` | main key, hover (S2) |
| `--take-press` | `#455d2c` | `#8eab6b` | main key, press (S3) |

| Token | Light | Dark | Where |
|---|---|---|---|
| `--tint-hover` | `rgba(110,140,74,.16)` | `rgba(159,187,124,.32)` | tinted key, hover; the border on hover is `1.5px solid var(--take)` in both themes |
| `--tint-press` | `rgba(110,140,74,.26)` | `rgba(159,187,124,.36)` | tinted key, press (text `--take-ink`, at least 4.5:1) |
| `--fire-hover` | `rgba(156,70,48,.10)` | `rgba(227,154,124,.12)` | destructive key, hover (border and text `--rose-ink`) |
| `--fire-press` | `rgba(156,70,48,.18)` | `rgba(227,154,124,.20)` | destructive key, press |
| `--state-hover` | `rgba(42,38,32,.06)` | `rgba(236,228,212,.07)` | outline key, row, chip — underlay on hover |
| `--state-press` | `rgba(42,38,32,.11)` | `rgba(236,228,212,.13)` | the same on press |

| Token | Value (both themes) | Where |
|---|---|---|
| `--press-scale` | `.98` | press of a key — not a row, not a field |
| `--disabled-border` | `1px dashed var(--line-1)` | disabled key or chip (S4): transparent fill, text `--disabled-ink`, **no `opacity`**, the reason in words beside it |
| `--disabled-ink` | `var(--sumi-3)` | text of a disabled control; a disabled field keeps the `--line-1` line |
| `--busy-delay` | `300ms` | the «виконується» indicator shows only if the wait is longer (V6) |
| `--busy-spinner` | `2px solid currentColor` | the border of the 14 px spinner left of the text; its right side is transparent, the size and the transparent side belong to the busy component (S5); under reduced motion the spinner is dots, not a rotation (V7) |
| `--field-line` | `1.5px solid var(--line-1)` | a field at rest |
| `--field-line-hover` | `1.5px solid var(--sumi-3)` | a field on hover |
| `--field-line-focus` | `2px solid var(--take)` | a field in focus or typing (D41-F1a) |
| `--field-error` | `2px solid var(--rose)` | the line of a field in error, at rest and in focus (D45-V2) — the error is always ALSO an icon and words under the field, never the colour alone |
| `--field-error-bg` | `var(--fire-hover)` | the light underlay of a field in error (D45-V2: «лёгкий фон») — the same terracotta underlay the destructive key takes on hover, so no new colour is invented |

> The board names the neutral ink, the muted ink, the border line and the destructive colour `--ink`, `--ink3`, `--line-bd` and `--fire`. The repo spells them `--sumi`, `--sumi-3`, `--line-1` and `--rose-ink`, and the rows above use the repo's names with the board's values.

### Motion — curves and durations (D41-V1…V7, DEC-335)

Declared once in `:root` (motion does not change with the theme). **No spring and no overshoot**: a curve whose control points leave 0…1 is a defect; `DesignRuleRatchetGuardTests` holds `cubic-bezier(` outside an `--ease-*` declaration at zero.

| Token | Value | Intent |
|---|---|---|
| `--ease-out` | `cubic-bezier(.2, .8, .2, 1)` | **Appearing** — a sheet, a panel, a row coming in (V1) |
| `--ease-in` | `cubic-bezier(.4, 0, 1, 1)` | **Leaving** — a sheet or a panel closing (V1) |
| `--ease-std` | `cubic-bezier(.2, 0, 0, 1)` | **A change of state** — a segmented thumb, a field line, a switch (V1) |
| `--dur-press` | `80ms` | Press of a key (V2) |
| `--dur-hover` | `120ms` | Hover, release of a key (V2); and the single «appearance» that replaces a move under `prefers-reduced-motion` (V7) |
| `--dur-appear` | `160ms` | A step replacing the content of a sheet, the panel closing, a page's content appearing (V3, V4) |
| `--dur-settle` | `180ms` | A swiped row settling, another open row closing (V5) |
| `--dur-fade` | `200ms` | The scrim, the day strip, a row shifting, a toast (V3, V5, V6) |
| `--dur-panel` | `220ms` | The desktop panel opening; a sheet closing (V3, V4) |
| `--dur-sheet` | `280ms` | A sheet opening (V3) — nothing is longer (V1: transitions ≤ 300 ms) |
| `--dur-tint` | `1200ms` | A new row's `tint` background fading out (V6) |

> The tokens exist and the curves with overshoot are gone; the plain `ease` keywords and the durations written as numbers are **not** moved onto them yet (D41-K-V1, the rest of #7618).

### 竹 take — bamboo green (primary action)

| Token | Value | Intent |
|---|---|---|
| `--take` | `#58733a` | Primary action colour, take underline |
| `--take-hi` | `#4f6a33` | Hover state |
| `--take-lo` | `rgba(88,115,58,.13)` | Selection tonal plane, chip selected |
| `--take-glow` | `rgba(88,115,58,.22)` | Text-shadow glow on primary key |
| `--take-rgb` | `88,115,58` | For `rgba(var(--take-rgb), α)` composition |
| `--take-ink` | `#495e30` | Take-coloured **text** on a paper-family background (links, eyebrows, `.asr-title`). `--take` itself is only 3.6:1 on `--paper` in light theme — fails WCAG AA 4.5:1 (#3393). Never use for fills/borders/underlines, where `--take` is correct. Retuned from `#4b6132` in #3590 — that value cleared every plain paper but only 4.44:1 on `--take-lo`. |

### 水 wave — water blue (brand motif)

| Token | Value | Intent |
|---|---|---|
| `--wave` | `#4a6075` | Brand flow motif, links |
| `--wave-lo` | `rgba(74,96,117,.14)` | Selection tint |

### Washi discipline elements (mastery-map palette)

| Token | Value | Discipline |
|---|---|---|
| `--wood` | `#6f8a4e` | 木 wood |
| `--fire` | `#b25a42` | 火 fire |
| `--earth` | `#bb8a3e` | 土 earth |
| `--metal` | `#9a958c` | 金 metal |
| `--water` | `#4a6075` | 水 water |

| Twin (text) | Value | Discipline |
|---|---|---|
| `--wood-ink` | `#4a5c34` | 木 wood |
| `--fire-ink` | `#8d3d28` | 火 fire |
| `--earth-ink` | `#705325` | 土 earth |
| `--metal-ink` | `#5b5750` | 金 metal |
| `--water-ink` | `#425669` | 水 water |

Used by `DisciplinePicker` chips and avatar aura gradients. Never labelled — colour is the only signal (see `component-canon.md §2`).

**The base tone is the plane, the aura and the line; the `-ink` twin is the LABEL (#3595, owner ruling 2026-08-05).** On the 14% chip plane in light the base tones read 2.01–4.05:1 — `--metal` 2.01, `--earth` 2.06, `--wood` 2.53 — so a discipline's own name was the least readable word on the surface, while all five pass in **dark**, which is why looking at one theme never found it. Each twin holds its element's **hue** (drift ≤ 0.7°) and moves only lightness/saturation, so the label and the aura beside it still read as one element; that was the explicit condition of the ruling, and it is what separates this from painting the label `--sumi` (rejected — it breaks §2 outright).

### 黄土 ouchre — warm secondary / warning

| Token | Value | Intent |
|---|---|---|
| `--ouchre` | `#b87333` | Warning state, attention |
| `--ouchre-hi` | `#c9843f` | Warning hover |
| `--ouchre-lo` | `rgba(184,115,51,.13)` | Warning tint |

### Accent — rare / reserved

| Token | Value | Intent |
|---|---|---|
| `--ai` | `#3a5466` | AI / informational indicators |
| `--ai-lo` | `rgba(58,84,102,.10)` | AI info tint |
| `--sakura` | `#c08a7a` | Accent — seasonal/emotional (rarely used) |

### Dock & plate interaction

| Token | Value | Intent |
|---|---|---|
| `--dock` | `rgba(220,205,178,.55)` | Nav-dock frosted plate background |
| `--plate` | `rgba(220,205,178,.55)` | FlowPlate frosted plate background |
| `--dock-h` | `calc(73px + max(env(safe-area-inset-bottom) - 10px, 8px))` | The dock pill's own footprint (mirrors `.dock-wrap`). The **feed** reserves this and nothing more — its rows are meant to recede under the dock |
| `--dock-fade-ramp` | `72px` | The `.dock-fade` roll-off band above the pill — the only band that tints content |
| `--dock-fade-h` | `--dock-h + --dock-fade-ramp` | Everything the shell paints over the bottom of a page. **Every body holding content at rest reserves this**, so its last row comes to rest above the fade at full tone (#3315, FlowDock spec § *Fade & bottom reserve*) |

### Typography

| Token | Value | Intent |
|---|---|---|
| `--sans` | `'Golos Text', 'Zen Kaku Gothic New', system-ui, sans-serif` | Body, UI labels, list rows (Golos Text is one variable file, wght 400–900; Zen Kaku Gothic New is the fallback for a character Golos Text does not carry) |
| `--display` | `'Cormorant Garamond', 'Zen Old Mincho', Georgia, serif` | Names and titles of entities in a hero, sheet titles and page titles (D12-H1, DEC-194, DEC-199) |
| `--num` | `'Golos Text', 'Zen Kaku Gothic Antique', system-ui, sans-serif` | Numerics, tabular data (`font-variant-numeric: tabular-nums`) |

`--serif` (Zen Old Mincho) is retired: no stylesheet uses it any more (#8250, F-36).

### Type scale

| Token | Value |
|---|---|
| `--text-xs` | `11px` |
| `--text-sm` | `13px` |
| `--text-base` | `14px` |
| `--text-md` | `15px` |
| `--text-lg` | `17px` |
| `--text-xl` | `20px` |
| `--text-2xl` | `26px` |
| `--text-3xl` | `32px` |

> Mobile floor: input / body ≥ `16px` (prevents iOS auto-zoom). Use `--text-base` (14px) for desktop-only controls; lift to `--text-md` (15px) or native `16px` on mobile inputs.

### Spacing scale

| Token | Value |
|---|---|
| `--space-1` | `4px` |
| `--space-2` | `8px` |
| `--space-3` | `12px` |
| `--space-4` | `16px` |
| `--space-5` | `20px` |
| `--space-6` | `24px` |
| `--space-8` | `32px` |
| `--space-10` | `40px` |
| `--space-12` | `48px` |
| `--space-16` | `64px` |

### Shadows

Shadows are soft tone-step depths only — no dramatic drop shadows (see `component-canon.md §0` law 2):

| Token | Value |
|---|---|
| `--shadow-sm` | `0 1px 2px rgba(42,38,32,.06)` |
| `--shadow-md` | `0 2px 8px rgba(42,38,32,.10)` |
| `--shadow-lg` | `0 4px 16px rgba(42,38,32,.14)` |
| `--shadow-xl` | `0 8px 32px rgba(42,38,32,.18)` |

---

## Dark theme overrides — 墨 (sumi ink)

Only tokens that change in dark mode are listed. Typography and spacing do not change.

### Surfaces

| Token | Light | Dark |
|---|---|---|
| `--paper` | `#e8ddc8` | `#181712` |
| `--paper-1` | `#eee5d3` | `#201d17` |
| `--paper-2` | `#f3ecdd` | `#28241d` |
| `--paper-deep` | `#dccdb2` | `#12100c` |

### Sumi text (warm paper-tone, never pure white)

| Token | Light | Dark |
|---|---|---|
| `--sumi` | `#2a2620` | `#ebe2cf` |
| `--sumi-2` | `#574f43` | `#aea48c` |
| `--sumi-3` | `#6a6153` | `#9a917f` |
| `--sumi-4` | `#b3a68d` | `#504a3e` |

### Borders

| Token | Light | Dark |
|---|---|---|
| `--line` | `rgba(42,38,32,.10)` | `rgba(235,226,207,.08)` |
| `--line-1` | `rgba(42,38,32,.18)` | `rgba(235,226,207,.14)` |
| `--line-soft` | `rgba(42,38,32,.12)` | `rgba(235,226,207,.12)` |

### Take (bamboo lightens at night)

| Token | Light | Dark |
|---|---|---|
| `--take` | `#58733a` | `#88a55f` |
| `--take-hi` | `#4f6a33` | `#9bb872` |
| `--take-lo` | `rgba(88,115,58,.13)` | `rgba(136,165,95,.14)` |
| `--take-glow` | `rgba(88,115,58,.22)` | `rgba(136,165,95,.20)` |
| `--take-ink` | `#495e30` | `#95af71` |

### Ouchre

| Token | Light | Dark |
|---|---|---|
| `--ouchre` | `#b87333` | `#c98843` |
| `--ouchre-hi` | `#c9843f` | `#d89a52` |
| `--ouchre-lo` | `rgba(184,115,51,.13)` | `rgba(201,136,67,.14)` |
| `--ouchre-ink` | `#7e4e23` | `#d19a60` |

### Rose

| Token | Light | Dark |
|---|---|---|
| `--rose` | `#a8472f` | `#c25a40` |
| `--rose-lo` | `color-mix(--rose 13%)` | derives from `--rose` |
| `--rose-line` | `color-mix(--rose 30%)` | derives from `--rose` |
| `--rose-ink` | `#903d29` | `#d58c79` |

This table exists because of **#4131**: rose was the one accent family with no table anywhere — its values were stated only in the prose bullet under *Added tokens* — and it is the one family whose values drifted, to the pair #3590 had measured and **rejected**. A value written once, in a sentence, next to eight families each written in a table, is not a small inconsistency; it is the row nobody diffs. `--rose-lo` / `--rose-line` need no dark override because `color-mix` re-derives them from `--rose`, which does have one.

### Wave, AI, discipline elements (lightened)

| Token | Light | Dark |
|---|---|---|
| `--wave` | `#4a6075` | `#6a86a0` |
| `--wave-lo` | `rgba(74,96,117,.14)` | `rgba(106,134,160,.16)` |
| `--wave-ink` | `#425669` | `#96a9bc` |
| `--ai` | `#3a5466` | `#6a8aa0` |
| `--ai-lo` | `rgba(58,84,102,.10)` | `rgba(106,138,160,.12)` |
| `--ai-ink` | `#385163` | `#96acbc` |
| `--wood` | `#6f8a4e` | `#8ba566` |
| `--fire` | `#b25a42` | `#ca6e54` |
| `--earth` | `#bb8a3e` | `#cf9f54` |
| `--metal` | `#9a958c` | `#b0aaa0` |
| `--water` | `#4a6075` | `#6a86a0` |
| `--wood-ink` | `#4a5c34` | `#8eb754` |
| `--fire-ink` | `#8d3d28` | `#dc927d` |
| `--earth-ink` | `#705325` | `#daa149` |
| `--metal-ink` | `#5b5750` | `#b4ab9c` |
| `--water-ink` | `#425669` | `#8aa7c3` |

`--wave-ink` and `--ai-ink` are the same split for the two accent tones (#3595): `--wave` fails only on its own `--wave-lo` wash in light (4.07:1) and on the raised papers in dark (3.70:1) — links are exactly what sits there — and `--ai` carries the CRM avatar's initials on an 18% wash of itself, 3.05:1 in dark.

### Dock / plate / key-press

| Token | Light | Dark |
|---|---|---|
| `--key-press` | `rgba(42,38,32,.07)` | `rgba(0,0,0,.22)` |
| `--dock` | `rgba(220,205,178,.55)` | `rgba(44,40,32,.55)` |
| `--plate` | `rgba(220,205,178,.55)` | `rgba(44,40,32,.55)` |

---

## D13 glass layer and gradients (DEC-202, DEC-217, #7310)

Layers over content are glass; a solid fill is used nowhere. **Glass alpha:** D13 fixes none, so none is invented — the tone is the existing `--dock` / `--plate` (`.55`, both themes), and what D13 adds is the blur, a 1px edge and a soft shadow. A sheet's body is the **opaque** gradient `--sheet-grad` (text on a sheet must clear AA over any content under it); the glass tone belongs to the dock, FAB, fan and the header.

| Token | Light | Dark | Rule |
|---|---|---|---|
| `--bg-top` | `#d2c2a4` | `#2f3727` | D13-T1 — stop 0% of `--bg-grad` (page background, vertical) |
| `--bg-mid` | `#e4d9c4` | `#22231d` | D13-T1 — stop 36% (dark: 50%) |
| `--bg-bottom` | `#f0e8da` | `#1a1915` | D13-T1 — stop 100%; the dock's fade ends on it |
| `--bg-bottom-rgb` | `240,232,218` | `26,25,21` | `--bg-bottom` as a triple, for the dock fade's transparent stops |
| `--sheet-top` | `#f4eee4` | `#2c2b24` | D13-L5 — `--sheet-grad` (sheet body, vertical); a top border, no «white plate» |
| `--sheet-bottom` | `#ece3d2` | `#211f1a` | D13-L5 |
| `--glass-blur` | `blur(18px) saturate(1.15)` | same | D13-L4 — dock, sheets, FAB, fan |
| `--glass-border` | `rgba(255,255,255,.5)`, 1px | `rgba(238,229,211,.14)`, 1px | D13-L4 |
| `--glass-shadow` | `0 6px 24px rgba(42,38,32,.12)` | `0 6px 24px rgba(0,0,0,.4)` | D13-L4 — layers over content only |
| `--scrim` + `--scrim-blur` | `rgba(232,221,200,.5)` + `blur(2px)` | `rgba(24,23,18,.5)` + `blur(2px)` | D13-L5 |
| `--header-glass` + `--header-glass-blur` | `rgba(238,229,211,.62)` + `blur(12px)` | `rgba(32,29,23,.62)` + `blur(12px)` | D13-T2 |
| `--take-glass` / `--take-glass-hover` | `--take` at 40% / 54% | same | D13-L6 — the main action, tinted, never filled; replaces §3a `--key-fill` |
| `--take-glass-border` / `--take-glass-blur` | `rgba(255,255,255,.55)` / `blur(14px)` | `rgba(238,229,211,.32)` / `blur(14px)` | D13-L6 |
| `--take-glass-ink` | `--sumi` | `--sumi` | flips with the theme as the backdrop does |
| `--tile-plane` (a launcher tile at rest, on the sheet) | `--dock` | `rgba(66,60,48,.72)` | the dock tone is invisible on the dark sheet gradient (measured), so the dark tile is a step lighter |
| `--key-on` (active dock key underlay) | `ink` 7% = `rgba(42,38,32,.07)` | `rgba(235,226,207,.07)` | D13-L7 |
| FAB active | glass + 1.5px `--take` outline | same | D13-L7 — no FAB exists in code yet, so no token is declared for it |

The action-pill tint `--tint` / `--tintBd` (D15-T1, D14-G2) is a second tint, not `--take-glass`; its dark base is still to be checked against the dark `--take`.

**z-order in code (reference, not a decision):** sheets `z-index: 27/28`, dock `29/30` — the dock is above the sheet (D13-L1).

---

## Semantic aliases — removed, do not reintroduce

The `--color-*` / `--sp-*` / `--radius-*` alias bridge was migrated to washi tokens at its call sites and
**deleted from `radzen-theme.css` in #1731** — none of those names resolves to anything today. The table
that used to sit here documented them as "the recommended way to reference tokens", and outlived them by
long enough to contradict the ink rule above (it mapped `--color-text-link` to `--take`, which fails AA
in light — #3571). Reference the primitives directly: `--sumi`/`--sumi-2`/`--sumi-3` for text,
`--take-ink` for take-coloured text, `--take` for fills and borders, `--ink-on-take` (`#181712`) for text
on a bamboo-green fill, and `--ouchre-ink` / `--rose-ink` for warning and error text (#3590).

**The pattern, so the next tone does not repeat it: a brand tone and its TEXT twin are different tokens.**
`--take` → `--take-ink` (#3393), `--ouchre` → `--ouchre-ink` and `--rose` → `--rose-ink` (#3590), the five
discipline elements plus `--wave` and `--ai` → their `-ink` twins (#3595 — which is every remaining
foreground token in the palette, so the tracked-gap list is now empty). Each base
tone stays what it always was — a fill, a border, a glow, a tinted plane — because darkening it to satisfy
text would repaint every surface it paints (`--ouchre` alone is a background 13× and a border 8×). A new
accent that will ever carry a word needs its twin computed at the same time, against **every** paper in
**both** themes: `--rose` was the worse one in DARK (3.23:1) while `--ouchre` failed only in LIGHT (2.82:1),
so a single-theme check finds one and misses the other. **And against the token's own tinted plane, not
only plain paper** — a status or identity ink almost never sits on bare paper: `--wave` clears every light
paper at 4.85:1 and fails at 4.07:1 on its own `--wave-lo` wash, which is the only surface it is actually
used on. Measure the PAIR.

`InkContrastGuardTests.EveryForegroundToken_IsClassified` enforces this from the other side: any token the
CSS paints as `color:`/`stroke:` must be classified as text ink, fill tone, ink-on-fill, externally themed,
or a tracked gap. A token nobody classified used to be a token nobody measured.

---

## Radzen bridge

Radzen component tokens are overridden in `radzen-theme.css` to mirror the washi system. Do not reference `--rz-*` tokens in custom components — use the washi primitives above.

---

## Added tokens (orphan triage 2026-06-27)

A live scan found 33 custom properties used in component CSS but defined nowhere — a parallel `--color-*`/`--sp-*`/`--radius-*` vocabulary plus genuinely-missing families. The duplicate-naming bridges were migrated to washi at their call sites and removed (#1731); these genuine additions remain (enforced by `TokenAllowlistGuardTests`, baseline 0):

- Radii: `--r-sm` 8 · `--r-md` 11 · `--r-lg` 14 · `--r-xl` 18 · `--r-pill` 100px.
- `--rose` / `--rose-lo` / `--rose-line` — destructive/alert accent (`#a8472f` light, `#c25a40` dark) — fills and lines only; **`--rose-ink`** (`#903d29` light, `#d58c79` dark) is the text twin (#3590).

  > The line above quoted a different pair until #4131, and not merely a stale one: they were the two values #3590 **measured and rejected**, so this doc named the failure in both themes. An error message sits on a tint of itself — the light candidate read 4.53:1 on plain paper but 4.01:1 on the live `.auth-error` pair, and the dark one 3.98:1 on the `--rose-lo` wash over `--paper-3`. Both are recorded in `radzen-theme.css`'s own comments next to the values that replaced them. `DesignTokenDocFidelityGuardTests` asserts this file against the stylesheet now, rather than trusting a reader to notice that line 6's "the CSS wins where they disagree" applies to the row in front of them.
- `--paper-3` — tone above `--paper-2`. `--space-7` 28px.
- `--take-line` / `--take-dark` / `--ouchre-line` — accent hairlines (theme-aware via `color-mix`). `--take-dark` (`= var(--take-hi)`) is also the correct background for a filled take button carrying `--ink-on-take` text: plain `--take` behind that text is only 3.7:1 in light theme, fails WCAG AA; `--take-dark` clears 4.5:1 in both themes (#3393).

> Migrated bridges (do not reintroduce): `--sp-*`→`--space-*`, `--radius-1/2`→`--r-sm/md`, `--color-text`→`--sumi`, `--color-surface`→`--paper-1`, `--color-border`→`--line`, `--text-1/2/3`→`--sumi/-2/-3`, `--border`→`--line-1`, `--zone-sunk`→`--paper-deep`, `--sel`→`--take-lo`, `--font-mono`→`--font-family-mono`, etc.
