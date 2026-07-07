# UI control language — lines over forms (FlowOS)

Trace ID: TRC-UI-CONTROLS-001
Status: LAW (owner 2026-06-21). The agreed behaviour and look of FlowOS controls. Build every control
FROM this document — do not re-derive per screen. Companion to TRC-UI-LIGHTNESS-001 (zones/lightness)
and TRC-SHELL-001 (shell/dock). Reference mockups in `docs/ui/`: `navdock6.html` (the canonical dock),
`input-line.html` (live line field), `auth-3btn.html` (auth as a 3-button plate), and the ratified flat
feed `pages/me/feed/mockup.html` (live lines in the feed — the old `feed-barrel-z2` barrel is removed).

This is an OS-like design (macOS + Cinnamon). Controls are quiet and linear; volume (fill) is reserved
for the single primary action on a surface.

---

## 1. Lines over forms

The default control is a **line**, not a filled/bordered box. Replace "dutые" (puffy) controls — plates,
fills, recessed keys-as-decoration — with lines.

1.1. **A line is drawn only where adjacency requires it.** Between neighbours (between stacked buttons,
     under a field that sits above other content). No frame *around* a control for its own sake. No
     adjacency → no line.
1.2. **Thin or slightly thicker, but avoid thick lines.** Default hairline ~1–1.5px; an emphasis line
     may go a little heavier. Never heavy rules.
1.3. **A line may carry minimal inner glow OR a light shadow, keyed to its "depth."** A line that reads
     as raised gets a faint glow; a line that reads as recessed gets a faint shadow. This gives a line
     a soft sense of plane through light, not through added shape. Keep it minimal (e.g. active field
     underline = take colour + small `box-shadow` glow in take).
1.4. **Lines are alive.** State is expressed by the line's behaviour, not by a box changing. Established
     examples: text fields (underline grows `scaleX 0→1` on focus, label floats); the feed (the barrel:
     bottom lines shorten/curve and fade with distance, content tilts on the Z drum). A control's state
     = where/how its line is, not what is pressed.
1.5. **In Blazor, a line is a managed value.** Store/drive the line's state (length, position, glow,
     grow-progress) in the component, not a static CSS border. The component owns the line's behaviour.

## 2. Rational use of space — the plate = grouping

Controls that **belong together logically** sit on a shared **plate** — exactly like the buttons on the
nav-dock. The plate is justified by **grouping, not decoration**: it says "these are one set." A plate is
NOT puffiness; it is a semantic container. Use it when several controls form one logical group (dock
buttons; the auth action row; a provider list). Within the plate, lines appear only between neighbours
(vertical hairline separators between dock keys; horizontal hairlines between stacked provider rows).

## 3. Combining controls — consistent, by one template

Do **combine** controls where it serves the user (e.g. a language toggle folded into another control,
the auth state read off the confirm button instead of a separate switch). But combining must be
**consistent, following one agreed template** — not improvised per screen. Define the combine-pattern
once, reuse it. (Auth example: the surface has exactly the user's real flows as buttons; current
mode is shown ON the confirm button, so no separate mode switch is needed.)

---

## The nav-dock — canonical control (reference: `navdock6.html`)

The dock is the reference implementation of this language. Do not redesign it; reuse its behaviour.

- **Bottom of screen, floating. Identical on all devices** (macOS dock + Cinnamon panel). Only the dock
  WIDTH adapts; the button form (icon over label) is the same on iPhone / iPad / Web.
- **Three buttons: Стрічка · Календар · Профіль.** (System/extra items are not in the dock.)
- **Buttons behave as slightly recessed keys (piano-like).** Active/press = **recess via tone-shift**
  (`--key-press`, a tonal step "inward") + the button **content** sinks 1–1.5px on `:active`/active.
  NO outer shadow, NO frame, NO fill plate behind the active key. The separators do not move; only the
  key content sinks.
- **Vertical hairline separators between keys** (the "gaps between keys"), tapering to transparent at the
  ends (`linear-gradient transparent→line→transparent`, ~54–60% height). These hairlines are what give
  the row its key feel.
- **The dock plate itself has no border and no shadow** — it reads via its own translucent tone
  (`--dock`, soft `backdrop-filter: blur`) plus the content **fade** (not blur) above it.
- Compact height (tight vertical padding; icon ~22px, label ~11px).

## Buttons — fill is reserved

- **Fill (volume) is allowed ONLY for a standalone primary button** (a lone call-to-action), and even
  then at most one per surface. **On a dock-plate there is NO fill** — the accent/primary key is marked
  by **tone/colour** (take text + take icon, heavier weight), exactly like the dock's active key. The
  action is read from its label («Увійти» / «Підтвердити»), not from a coloured pill.
- Secondary / mode / option controls are linear (text + optional icon, state via a line), grouped on a
  plate when they belong together.
- A pressed button (any) gives the same recessed-key feedback as the dock: tone-shift inward + 1–1.5px
  content sink, no shadow.

## Fields — live lines (reference: `input-line.html`)

- Field = **bottom line only**, no box. Quiet base hairline (tone); on focus the underline **grows from
  centre** (`scaleX 0→1`) in take, with a minimal inner glow (1.3). Floating label rises on focus or when
  filled (`:not(:placeholder-shown)` — not `:valid`). Trailing icons (eye, etc.) are quiet, no volume.

## Segmented / toggle controls — moving line

- A segment/toggle shows state by a **line that moves** to the active item (spring motion), not by a
  filled pill. A short **vertical hairline** may separate the words; when the divider must sit on a
  meaningful axis (e.g. page centre), build the control as `grid 1fr auto 1fr` with the divider centred.
  Do NOT draw a full solid baseline under the whole control unless adjacency needs it.

## Logo / wordmark

- The product logo is the supplied **flow OS wordmark**, used **mono** via inline SVG + `currentColor`
  (`color: var(--sumi)`), so it flips with the theme. It replaces both an icon and the text on the auth
  screen and in the header. No aura behind it on auth (kept clean). Original green+ochre source archived.

## Mobile rule (restate)

- On mobile, show **only what fits**; the rest **slides up from the bottom** (bottom-sheet), the same as
  the calendar's date mini-menu. (Auth example: «Соцмережі» opens the provider list as a bottom-sheet on
  mobile; on wider screens it can be an inline plate group.)

## CODE / IMPLEMENTATION FLAGS

1. Tokens: `--key-press` (tonal recess step, per theme), `--line` / `--line-soft` (hairline tones), take
   glow via `box-shadow` in `rgba(var(--take-rgb), α)`. Light + dark ladders; same law both themes.
2. Make the line a component-owned value in Blazor (position/length/glow/grow as state or CSS custom
   props the component sets), so lines can be "alive" and driven — not static borders.
3. Recessed-key feedback = tone-shift + content `translateY(1–1.5px)` on active/press; never box-shadow.
   Keep separators on a non-moving layer so they don't sink with the key.
4. One filled (primary) control per surface; everything else linear/tonal.
5. Honour TRC-UI-LIGHTNESS-001 (grain via tone, contrast floor on content/actions, `prefers-reduced-
   motion` → live-line animation goes static).
