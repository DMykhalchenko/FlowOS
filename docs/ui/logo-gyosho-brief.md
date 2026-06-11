<!-- STATUS: SUPERSEDED — brand mark is the word "flow" (monoline, no kanji). See brand-mark-wordmark-and-spinner-addendum-002.md. Current truth: .claude/skills/frontend-ux/references/brand-mark.md -->

# Logo Direction & Build Brief — 忍 Gyōsho (addendum)

Trace ID: TRC-LOGO-GYOSHO-001
Related: TRC-DESIGN-CONCEPT-001, design-concept-addendum-palette-logo.md, TRC-CC-HANDOFF-001
Status: DIRECTION SETTLED · build is a Claude Code task

---

## Decision

The logo is the kanji **忍 (nin / osu — perseverance)** rendered as a **gyōsho
(行書, semi-cursive brush) glyph**, free-standing — **no backing plate / seal
square**. "Flow" is expressed *inside the stroke styling* (the brush form itself
carries movement), not as separate text or an added flow element.

This supersedes the earlier static seal-on-green-square treatment for the primary
mark. The bamboo-green square is no longer the logo; the brush glyph is.

### Settled attributes
- **Style**: gyōsho (semi-cursive) — flowing but still legible as 忍. Not full
  sōsho (too illegible at small sizes), not stiff kaisho.
- **Treatment**: **Tilted brush** — a slight rotation (~4°) gives forward motion
  without breaking legibility. Chosen over upright, skewed, and heavy variants.
- **No backing plate** — ink on paper, the glyph stands free.
- **Colour**: `--take` (bamboo green); `--ouchre` variant for tenant contexts.
- **Static** — no animation (per design-philosophy principle 4). The motion is in
  the *form* of the brushstroke, frozen, not in movement.
- **Text**: the wordmark "FlowOS" (Mincho serif) stays in the full lockup for
  recognisability; the glyph alone is the compact mark (nav, favicon).

### Why this direction
The glyph already carries the meaning the old wordmark-beside-seal repeated. A
brushed, slightly tilted 忍 is self-sufficient: perseverance (the kanji) rendered
with flow (the brush) = both halves of "FlowOS" fused in one mark instead of
glued together. Reached by comparing six font-approximation directions
(see brand-assets/washi-logo-gyosho-directions.html).

---

## Why this is a Claude Code build task (not finished here)

The chat prototype uses a web font (Yuji Syuku) with a CSS tilt — a *direction
approximation*, not the final asset. A web font won't give true wet-brush nuance,
and hand-drawing 9-stroke kanji geometry blind (no render loop) risks a distorted
glyph.

The user's insight — **"take the kanji apart into shapes and reassemble"** — is
exactly right, and it is work Claude Code can do properly because it has the
tools chat lacks here:
- A real **render loop**: render SVG→PNG headless (Playwright/Puppeteer), look at
  the result, correct it — without a human in the loop each iteration.
- **Vector tooling**: `fonttools`, `svgpathtools`, `shapely` to extract the 忍
  glyph from a real calligraphic gyōsho font as actual contours, decompose into
  components (top radical 刃 + bottom 心), reassemble, transform.
- On-disk iteration and versioning.

So the glyph becomes a **real vector built from real calligraphic contours**, not
chat's blind imitation.

---

## Build brief for Claude Code

Goal: produce the final 忍 logo as a clean SVG (plus a 16px-optimised variant).

Steps:
1. Pick a **gyōsho/brush kanji font with a libre licence** (e.g. an OFL
   calligraphic Japanese face that contains 忍). Verify licence allows
   logo/derivative use.
2. Extract the **忍 glyph as vector contours** (fonttools → glyf/CFF outlines →
   SVG path).
3. Decompose into components if helpful (刃 over 心) to adjust stroke balance and
   the flowing connections of semi-cursive form.
4. Apply the **~4° tilt** and tune weight/contrast so it reads as a confident
   brush mark.
5. Render headless at **64 / 32 / 16 px** on both `--paper` (light) and sumi
   (dark) backgrounds; **inspect**. The brush form must stay legible as 忍 at 16px
   — if the flowing version muddies, produce a **slightly simplified (more kaisho)
   16px favicon variant** while the full gyōsho is used at larger sizes (a normal
   two-tier mark).
6. Optionally hint **kasure** (dry-brush) on terminal strokes via a subtle ragged
   edge or texture mask — keep restrained; it should read as ink, not noise.
7. Output: `forge/brand/nin-gyosho.svg` (full), `nin-gyosho-16.svg` (favicon),
   plus `--take` and `--ouchre` colour variants. Provide as a Blazor logo
   component consuming `currentColor` so theme/colour swap is trivial.

Constraints:
- Static only — no animation, no `<animate>`.
- Colour via `currentColor` / CSS var, not hard-coded, so `--take`/`--ouchre` and
  light/dark work without separate files.
- A calligrapher may later refine the true stroke order/connections; the vector
  should be clean enough to hand off but is acceptable as the working mark.

---

## What stays from prior logo notes
- Compact mark = glyph only; full lockup = glyph + "FlowOS" Mincho wordmark.
- Element/discipline colours never appear in the logo (brand vs mastery-map are
  distinct roles — design-concept-addendum-palette-logo.md).
- Sizes 16/32/64; legibility at 16 is the gating constraint.

## Supersedes / updates
- `design-concept-addendum-palette-logo.md` §2 (logo): the "static seal, bamboo
  square" description is replaced by this free-standing gyōsho 忍 direction. Keep
  that file's motion stance (§3) — unchanged and reinforced here.
- Reference mockup: `brand-assets/washi-logo-gyosho-directions.html` (direction
  comparison, Tilted brush chosen).

---

## References
- `docs/product/design-philosophy.md` — the mark section, stillness principle
- `docs/product/design-concept-addendum-palette-logo.md` — prior logo/motion notes
- `docs/ui/claude-code-handoff.md` — add this build task to the logo work
- `docs/ui/brand-assets/washi-logo-gyosho-directions.html` — direction prototype
