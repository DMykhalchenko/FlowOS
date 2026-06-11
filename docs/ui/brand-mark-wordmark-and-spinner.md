<!-- STATUS: SUPERSEDED — this doc and addendum-001 are superseded by addendum-002 (TRC-BRAND-WORDMARK-001-A002). Current truth: .claude/skills/frontend-ux/references/brand-mark.md -->

# Brand Mark Revision — Flowing Wordmark + 忍 Spinner

Trace ID: TRC-BRAND-WORDMARK-001
Supersedes: logo-gyosho-brief.md §logo-role (the standing 忍 is no longer the
primary header mark — see below). The gyōsho 忍 drawing work is REUSED, repurposed
to the spinner.
Related: design-concept.md (washi tokens/type), design-philosophy.md (stillness +
transient-motion exception), loading-and-progress-spec.md (ensō spinner — the 忍
spinner joins this as the loading family), icon-system-spec.md, flow-line-system-spec.md
Status: Direction SETTLED · geometry is a Claude Code render-loop task (NOT authored
blind — letterforms/glyph require sighted iteration).

---

## Decision

1. **Primary logo = a flowing monoline wordmark** built around "flow" (FlowOS),
   where the letterforms are drawn as one continuous brush-like line — the loop of
   the `o` carries the flow. This *is* the flow motif, expressed as the wordmark,
   not as an overlay on layout.
2. **The 忍 glyph moves to the loading spinner.** It is no longer the header mark.
   It is not discarded — it gains a sanctioned, motion-legal home (loading is the
   one place motion is allowed). The existing gyōsho 忍 drawing work feeds this.
3. This **resolves the earlier conflict** ("is 忍 the only brand glyph?"): 忍 is no
   longer competing with the wordmark for the header — they occupy different roles
   (identity vs. loading state).

Where each lives:
- **Wordmark** → header (replaces the old 忍 seal), landing hero, sidebar brand slot.
- **忍 spinner** → loading states (alongside / as a sibling of the ensō arc spinner
  from loading-and-progress-spec.md).

---

## The flowing wordmark — concept & rules

Reference that sparked it: a monoline "flow" where the `o` is a single fluid loop
(user-provided). **Take the technique, not that drawing** — the reference is a blue
retro sans; ours must be washi.

Rules:
- **One continuous monoline.** The word reads as a single brush stroke / gesture —
  one nerve through the letters, the `o` (and/or `w`) looping as the flow.
- **Washi typography, not the reference's face.** Drawn in the spirit of our type
  (Zen Old Mincho / Zen Kaku) and brush language — NOT the blue rounded retro sans
  of the reference. Do not copy that letterform.
- **Brush modulation, not shadows.** Give the line life the washi way: the stroke
  *varies in width and tone along its length* (thick→thin, wet→dry / かすれ at
  terminals), like a sumi brush — this is the native alternative to light/shadow
  for material richness. NO drop-shadows, NO light-source modeling (those are
  Western volume tricks and break design-philosophy §3).
- **Colour:** `--take` (bamboo) primary; works on both themes via currentColor-style
  theming. One ink.
- **Static.** The wordmark is still by default (design-philosophy §4). It MAY draw
  on once at first load on the landing hero (transient, like the ensō) — but in the
  header/sidebar it is static.
- **"OS" treatment:** decide on render — "flow" is the fluid part; "OS" may be
  quieter (lighter weight, set companion) so the flow reads as the hero of the mark.
- **Legibility first.** It must read as the word at 忍-seal sizes (down to ~24px in
  the sidebar) and on mobile. If the fluid loop hurts legibility small, provide a
  simplified small-size variant (optical sizing, same principle as the icon tiers).

What NOT to do:
- Don't reproduce the reference's blue retro sans letterforms.
- Don't add shadows, glow, gradients, or a light source.
- Don't make it a script/handwriting font — it's a designed monoline gesture, not
  cursive.
- Don't let the loop turn the word into an abstract squiggle — it must stay "flow".

---

## The 忍 spinner — concept & rules

The gyōsho 忍 (from logo-gyosho-brief.md) becomes a loading indicator.

Rules:
- **Stroke-draw, not spin.** Prefer animating 忍 as brush strokes drawing on (the
  way the character is written, stroke order), looping the draw — NOT rotating the
  glyph. A spinning kanji becomes an illegible wheel and loses its meaning as 忍.
  (Render-loop: test draw-on vs. a gentle ensō-style sweep; pick what stays legible
  and calm.)
- **Loading family.** It is a sibling of the ensō arc spinner (loading-and-progress
  -spec.md). Tiered by wait time like the rest; the 忍 spinner is the brand-flavoured
  option, ensō arc the neutral one — decide where each is used (e.g. 忍 for full-page
  brand loads, ensō for inline/component waits).
- **Brush language, same hand as the wordmark.** Monoline brush, `--take`, varies
  like a real stroke — so spinner and wordmark read as one brand hand.
- **Respects `prefers-reduced-motion`:** static 忍 (already-drawn) when reduced.
- **Transient/loading only** — this is the sanctioned motion home; nothing here
  contradicts stillness-by-default.

---

## Brand coherence (the through-line)

Two elements now (wordmark + spinner) must read as one brand:
- **Both monoline brush gestures** — same width-modulation language, same `--take`
  ink, same "single confident stroke" character.
- The wordmark is the *resting* gesture (static identity); the 忍 spinner is the
  *moving* gesture (loading). Same hand, different state.
- This replaces the single-seal model with a **two-state brand**: identity at rest =
  flowing word; identity while waiting = 忍 forming. Coherent because both are the
  same brush.

---

## Honest boundaries
- **Geometry is NOT done here and must not be authored blind.** Letterforms and the
  glyph are exactly where unsighted curve-drawing fails worst. Claude Code draws
  both in its render loop (sighted: draw → inspect PNG → correct), iterating on the
  loop geometry, brush modulation, optical small-size variant, and the spinner
  motion. This doc fixes the *concept and constraints*; the render loop produces the
  *artwork*.
- Earlier `logo-gyosho-brief.md` standing-忍-as-logo decision is superseded for the
  header role; its 忍 drawing work is reused for the spinner.

## First slice (Claude Code, sighted)
1. Wordmark: draft the monoline "flow(OS)" with brush width-modulation, `--take`,
   both themes; render at header / sidebar (~24px) / hero sizes; provide a small-size
   legibility variant if needed.
2. 忍 spinner: stroke draw-on animation from the gyōsho 忍; reduced-motion static;
   place in the loading family next to the ensō arc.
3. Show both together to confirm they read as one brush hand before wiring into the
   shell (header, sidebar) and loading states.
