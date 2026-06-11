# Brand Mark — Current Truth

Trace ID: TRC-BRAND-WORDMARK-001
Related: design-concept.md (TRC-DESIGN-CONCEPT-001), design-philosophy.md (TRC-DESIGN-PHILOSOPHY-001),
  loading-and-progress-spec.md, flow-line-system-spec.md (TRC-FLOWLINE-001)
Status: Logo concept SETTLED. Geometry = Claude Code render-loop task (sighted iteration).
Decision history: see docs/_archive/brand-mark-addendum-001-dragon-enso.md and
  docs/_archive/brand-mark-addendum-002-flow-wordmark.md.

---

## Logo — SETTLED

**The logo is the word "flow" — text only.**

- **Just the word "flow".** No kanji. No separate badge/emblem. No "OS" in the mark. No figure of any kind.
- **Accent on the "o"** — the `o` is the expressive letter, drawn as a fluid loop (the flow). One `o`, no doubling.
- **One continuous monoline**, washi brush character: stroke varies in width/tone along its length (thick→thin, dry/かすれ terminals) — material life from the brush, NOT from shadows, glow, gradients, or a light source.
- **Colour:** `--take` (bamboo) ink, themed for light/dark via currentColor.
- **Static** by default; MAY draw-on once at first load on the landing hero only (transient); static in header/sidebar. Respects `prefers-reduced-motion`.
- **Washi typography** — drawn in the spirit of our type (Zen Old Mincho / Zen Kaku), NOT a blue retro sans reference. Take the technique (monoline, flowing `o`), not that letterform.
- **Legible** down to ~24px (sidebar); provide a small-size variant if the fluid `o` hurts legibility small (optical sizing, same principle as icon tiers).

### Explicitly not the logo (voided explorations)
- No 忍 kanji anywhere — logo, UI, marketing. Voided.
- No dragon, no S-curve creature, no figurative element. Voided.
- No badge/emblem, no circle mark, no green square seal. Voided.
- No "OS" in the mark.

---

## Spinner / loading indicator — OPEN

The loading spinner is NOT decided. `loading-and-progress-spec.md` holds the ensō arc as one candidate, but no brand spinner has been approved. Leave open until decided. Do not assert a spinner choice.

---

## Product name in prose

The product name remains **FlowOS** in prose, headers, and documentation. The *logo* is "flow"; the product is still named FlowOS in running text.

---

## Brand coherence rules

- Logo, flow line, and mastery map are three distinct visual roles — never blend.
- Element/discipline colours (mastery map) never appear in the logo. Brand colour is `--take` only.
- The logo is quiet; product voice comes from the system, not from the mark.

---

## Geometry (Claude Code render-loop task)

Letterforms and the fluid `o` are where blind authoring fails. The logo is drawn sighted:

1. Draft the "flow" wordmark: monoline, flowing `o`, brush width-modulation, `--take`, both themes.
2. Render at hero / header / sidebar (~24px) sizes; small-size variant if needed.
3. Show options; nothing else (no badge, no spinner, no kanji) in this slice.
