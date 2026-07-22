<!-- STATUS: ARCHIVED — 忍 engraved logo final treatment (low-contrast engrave, one-time depth glint). Voided: no kanji anywhere in brand. Current brand truth: brand-mark-wordmark-and-spinner.md (TRC-BRAND-WORDMARK-001). -->

# Logo 忍 — Final Treatment (addendum to logo-gyosho-brief)

Trace ID: TRC-LOGO-GYOSHO-001 (addendum 2)
Supplements: logo-gyosho-brief.md, design-concept-addendum-palette-logo.md
Related: washi-landing-wave-hero.html (wave motif — separate from logo)
Status: SETTLED — final treatment locked. Build is a Claude Code task.

---

## Final decision (locks the open treatment questions)

The mark stays **gyōsho (semi-cursive brush) 忍, free-standing, no plate, static,
neutral colour** as already decided. This addendum settles the surface treatment:

### 1. Engraved, but low-contrast (tone near the background)
The glyph is **engraved/embossed into the washi surface**, NOT a high-contrast
green seal. Its tone sits **close to the surrounding paper** — the mark reads as
a quiet deboss in the paper (like a blind-embossed stamp), revealed by subtle
edge light/shadow rather than by colour contrast. This embodies "practitioner is
the subject; the tool is quiet" (design-philosophy §5). The mark whispers.

- Light theme: glyph tone slightly darker/recessed vs `--paper`, edges catching
  a faint highlight (top) and shadow (bottom) — embossed, not printed.
- Dark theme: same idea on sumi paper — recessed, low-contrast, warm.
- Neutral colour only (no element/discipline colours — brand stays separate from
  the mastery map). Where a colour reads, it's `--take` / ochre, muted.

### 2. The transient depth-glint ("surface under surface")
In the **depth of the engraving**, a faint glint appears **for a moment, once**,
then is gone. This is the honest, non-nagging version of the coin-logo effect
that started this whole exploration:

- On first appearance (page/app load), a soft highlight passes through the
  engraved channels of the glyph **one time** — as if light caught the carved
  depth — then settles. The mark is static thereafter.
- It is **transient**, not looped, not on hover-forever — consistent with
  design-philosophy §4 (motion only at transient moments) and the landing
  wave motif (both reveal once at entrance, then rest).
- Very subtle: a brief, low-opacity sheen in the carved depth, not a flashy
  shine. It should read as "the depth caught the light for an instant," easy to
  miss — intrigue, not announcement.
- **Respects `prefers-reduced-motion`**: with reduce, NO glint — the mark renders
  in its final static engraved state immediately.
- The glint is the ONLY motion the logo ever has, and only at first paint.

### 3. Unchanged
- Gyōsho semi-cursive 忍, ~4° tilt, free-standing, no backing plate.
- Neutral (`--take`/ochre), static after the one glint.
- Three-size legibility (16/32/64); 16px may use a simplified engrave.
- Full lockup = glyph + "FlowOS" Mincho wordmark; compact = glyph only.

---

## Relationship to the wave motif (kept separate)
- The **wave** is a landing background/visual motif in **U-Wuxing element colours**
  (wood→fire→earth→metal→water), flowing diagonal lines, transient draw-on
  (see washi-landing-wave-hero.html). It is a marketing-surface motif.
- The **logo** is separate: neutral, engraved, its own transient glint. Same
  *spirit* (quiet, reveals once) and same *family* (washi, brush) but NOT merged
  into one mark. Element colours live in the wave (marketing) and the mastery map
  (product) — never in the logo. This preserves the brand-vs-mastery boundary.

---

## Build notes for Claude Code (extends logo-gyosho-brief.md)
- Produce the gyōsho 忍 vector (per logo-gyosho-brief.md steps), then apply the
  **low-contrast engrave**: tone near background + edge highlight/shadow (SVG
  filters: `feGaussianBlur`+`feOffset` for emboss, or layered strokes). Keep it
  legible at 16px — at small sizes the emboss may need simplifying to a single
  tone step.
- Implement the **one-time glint** as a CSS/SVG animation on first paint only
  (e.g. a masked highlight sweep clipped to the glyph's engraved paths, run once,
  no iteration), gated behind `prefers-reduced-motion: no-preference`. Provide a
  static fallback that is the default rendered state.
- Deliver as a Blazor component: static engraved SVG by default; the glint is an
  enhancement layer that runs once on mount and never again.
- currentColor for the neutral tone so theme swap works; emboss light/shadow via
  theme-aware tokens.

## Updates
- Supersedes the "static seal, bamboo square" and any high-contrast assumption in
  design-concept-addendum-palette-logo.md §2 and logo-gyosho-brief.md — the mark
  is now a low-contrast engrave with a one-time depth glint.
- design-philosophy.md mark section: the 忍 rationale still holds; add that the
  mark's depth reveals once and rests (intrigue without nagging).

## References
- logo-gyosho-brief.md — gyōsho extraction/build steps
- design-concept-addendum-palette-logo.md — palette, motion stance
- washi-landing-wave-hero.html — the separate wave motif
- design-philosophy.md §4 (stillness; transient exception), §5 (quiet tool)
