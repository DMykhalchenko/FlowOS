# FlowOS — Design Philosophy

Trace ID: TRC-DESIGN-PHILOSOPHY-001
Related: TRC-DESIGN-CONCEPT-001, TRC-VISION-001, TRC-CONSTITUTION-001
Status: Active — the "why" beneath the design system

---

## Why this document exists

`design-concept.md` defines *what* the design is (palette, type, components).
This document defines *why* it is that way. When a future decision is unclear,
this is the tie-breaker. Tokens change; the reasoning should not, unless the
reasoning itself is reconsidered deliberately.

---

## The central idea

FlowOS is a platform for people who teach movement. Movement practice — yoga,
pilates, dance, martial arts — is built on patience, repetition, and a long path
toward mastery. The interface should feel like it was made by people who
understand that, not like generic software pointed at a wellness market.

The visual language is drawn from Japanese woodblock and ink-wash (sumi-e)
painting on washi paper. This is not theming for its own sake. It resonates with
the product's substance: the practitioner's path, earned reputation, discipline,
and flow. Form follows meaning here, not fashion.

---

## Principles

### 1. Form follows meaning, not trend
Every visual choice should trace back to something true about the product. The
washi paper is the practitioner's surface for building reputation. Bamboo green
is life and action. The 忍 (perseverance) mark is the spirit of the long path.
If a visual element can't be traced to meaning, it is decoration, and decoration
is the first thing to cut.

### 2. Earthy harmony over contrast
The palette is warm and neighbouring on the spectrum — bamboo green and ochre are
relatives, not opposites. We rejected vermilion-on-green precisely because
fighting colours create tension the product shouldn't have. Movement practice is
grounding; the interface should feel grounded. Harmony is a feature.

### 3. Depth through substance, not effbubble
Hierarchy comes from warm tone steps and hairline borders — the way real paper
and ink layer — not from drop shadows or glassmorphism. The materials are honest:
paper, ink, a seal. We don't simulate depth we haven't earned.

### 4. Stillness over motion
This was learned, not assumed. Animation on persistent elements (a logo, a
brand mark) pulls attention and creates low-grade discomfort over time. The
system is static by default. Movement, if ever introduced, belongs to transient
moments (a one-time load, a deliberate reveal), never to elements the user lives
with. A calm interface respects attention. The practitioner's work is the
motion; the tool should hold still.

### 5. The practitioner is the subject; the tool is invisible
On tenant-facing surfaces, the student sees the practitioner's identity, not
FlowOS. The platform is the washi — the surface that makes the work visible,
not the work itself. Restraint in branding is the product working correctly.

### 6. Partners, not hierarchy
Practitioners and studios are equals. The constitution's "practitioner-first"
is about ownership and lock-in, not about diminishing studios in the interface.
Shared components (one tile, role-aware data) express this: same structure,
different content, no party made smaller.

### 7. Honest restraint over engagement tricks
No dark patterns, no attention-mining motion, no manufactured urgency. The
constitution forbids optimising engagement against wellbeing; the design must
embody that. Quiet, legible, calm. The product earns continued use by being
genuinely useful, not by being sticky.

---

## Mastery as a colour map (the central visual concept)

A practitioner's mastery is not a single linear score (no ladder of ranks).
It is a **map of competence across disciplines**, expressed in colour.

- Disciplines cluster by an internal five-element logic (used to assign colour
  families, never surfaced as esoteric labels in the UI). Related practices share
  a colour family.
- Two honest sources feed mastery, shown as two visual channels:
  - **Recognition** (Довіра — trust earned through shared acts) → colour saturation
  - **Practice** (repetitions — work actually done) → glow / aura intensity
- A practitioner with deep recognition but few repetitions reads differently from
  one who has practiced long but is newly trusted. The map shows the *nature* of
  mastery, not just its size. This honesty is the point.
- The aura behind the avatar is the blend of a practitioner's elements, bleeding
  into the page — the profile is literally coloured by the character of their
  practice.

Довіра is the irreducible base unit. It never changes meaning. Everything else
is derived from it.

The competence map is static. Its richness comes from colour and composition,
not movement.

---

## The mark: 忍

> **SUPERSEDED** — the brand mark is now the word **"flow"** (monoline brush, flowing `o`, `--take`, no kanji, no badge). See `brand-mark-wordmark-and-spinner-addendum-002.md` (TRC-BRAND-WORDMARK-001-A002) or `.claude/skills/frontend-ux/references/brand-mark.md`. The `FlowOSSeal` (忍) component remains in use as the admin-shell legacy mark (#602), not the new brand mark.

The logo is a seal bearing 忍 (nin / osu) — perseverance, endurance; the spirit
of the martial path. It makes the mark a small manifesto: this is a tool for the
long, patient work of mastery.

We explored richer treatments (a coin with a sliding highlight, a water-worn
stone in a stream of flow-lines, animated element-coloured glints). They were
beautiful and clarified the concept — but the animation pulled focus and the
elaboration competed with the mark's quiet meaning. We returned, deliberately, to
a static seal. The exploration was not waste: it is why we know the seal is right
and why the system is static.

The seal stays neutral (bamboo green, or ochre in tenant contexts). The element
colours live in the practitioner's competence map, not in the brand mark. Brand
and mastery-map are distinct visual roles and must not blur.

---

## What we deliberately rejected, and why

- **Neon / acid green** — too electric; contradicts grounded calm. → muted bamboo.
- **Vermilion as primary** — fights the green; creates tension. → earthy bamboo+ochre.
- **Animated logo / sliding glint** — pulls attention, tires over time. → static seal.
- **Linear mastery ladder (ranks)** — too one-dimensional; hides the nature of
  mastery. → multi-discipline colour map.
- **Esoteric labels in UI** (element glyphs, rank names) — opaque to users. →
  colour and discipline names only; the logic stays internal.
- **Drop-shadow / glass depth** — dishonest materials. → tone steps + hairlines.
- **Generic SaaS gradients, lotus/namaste clichés, jewelry-store serifs** — point
  at a market instead of understanding it.
- **Pure black dark mode** — cold. → warm sumi-soaked near-black.

---

## A note on process

This philosophy was reached through cheap iteration in throwaway prototypes —
trying directions and discarding them before any of it touched production code.
That is the intended use of exploration: spend the cheap currency (a prototype)
to avoid spending the expensive one (built, shipped, regretted). When a direction
is already known, skip the search and state it. When it isn't, exploring is not
indecision — it is how the reasoning above was earned.

---

## References

- `docs/product/design-concept.md` — the applied system (tokens, type, components)
- `docs/ui/archetypes.md` — foundations, components, archetypes
- `docs/product/vision.md` — teacher-first positioning
- `docs/product/product-constitution.md` — the commitments design must embody
- `docs/product/trust-economy.md` — Довіра, mastery, competence map mechanics
