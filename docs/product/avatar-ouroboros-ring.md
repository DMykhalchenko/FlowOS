# Avatar — ouroboros ring (discipline-light ligature)

Trace ID: TRC-AVATAR-OUROBOROS-001
Status: DIRECTION CONFIRMED (owner 2026-06-19). Component spec for the feed-item / profile avatar.
Mockup: `docs/ui/_mockup-14-avatar-ouroboros.html`. Related: TRC-FEED-VOCAB-001, design-philosophy aura
(2 axes: saturation←Довіра, glow←practice), light model, trust-economy.md (+1 mastery base per event).

---

## Concept

The avatar is NOT a filled "tile" (the old PowerPoint-cube look — diagonal gradient + box-shadow — is
rejected). It is a **plain open ring (ouroboros)** drawn around the name's first letter, carrying the
person's discipline-light. Transparent centre; the card background shows through. The ring is the first
object in the group and **sets the composition height**.

## Geometry (owner)

- **First letter of the name sits INSIDE the ring** — the ring frames the letter.
- The ring is an **open circle** (a gap = ouroboros: it never quite bites its own tail = practice is
  never finished).
- **Tapered stroke** (brush-stroke / mazok): thin tail → slightly thicker head. The thickening is
  small. Implemented as a thin body arc + a short thicker head arc (round linecaps).
- The gap is **rotated so the two open ends continue the stroke of the letter** — the ring ends flow
  into/out of the first glyph; ring + letter read as one piece of lettering (a ligature).
  - The gap position is **glyph-dependent**: "А" ends aim into its right diagonal/serif; "О" into its
    curve; "М" into its valley. In implementation the end-points are **computed per glyph**, not fixed.
- Transparent background; no fill inside; no box-shadow. Depth comes from the light, not shadow.

## Light = discipline aura along the arc

- The stroke carries a **gradient of the person's disciplines** along the arc (earth #b6852f, fire
  #c2603e, metal #9a9a9a, water #3f6b8f, wood #5e7a3f). The avatar shows the **person's accumulated
  light** (their practice across disciplines), NOT the discipline of the current event/card.
- This is the profile aura folded down into avatar size — reuse the aura formula (2 axes) rather than
  inventing a new one. Dominant discipline = longer / brighter segment of the arc.

## Growth (owner)

The ring **lengthens with events** (the +1 mastery base per participation, from trust-economy.md):
- novice = short arc, single colour, large gap;
- practitioner = longer arc, 2 colours, smaller gap;
- master = near-complete circle, multi-colour, the gap minimal (hidden behind the letter).
The visible path IS the growth. Mastery-based, independent of the trust gate (TRC-TRUST-3CONTRIB-001).

## Size degradation

One path, different radius:
- large (≈64px) = full arc with discipline segments + tapered head;
- medium (≈48px) = arc, lighter taper;
- small (≈30px, e.g. stack/type list icon) = thin arc in the **dominant discipline colour only**, no
  segments, no taper. Letter shrinks with it.

## CODE / IMPLEMENTATION FLAGS

1. SVG component, props: first-letter, discipline-distribution (the aura data), size. Renders the
   tapered open arc + gradient + the glyph centred, transparent bg.
2. Gap end-points computed per glyph so the ends continue the letter's stroke (a small per-letter
   offset table or metric-based calc). Static mockup approximates this; real impl must align ends.
3. Arc length / gap = function of accumulated mastery (events); colour distribution = function of the
   person's discipline aura. Both come from existing data; no new measurement.
4. Tapered stroke = body arc (thin) + head arc (thicker), round linecaps; OR a variable-width path.
   Keep the thickening subtle.
5. Degrade to dominant-colour thin ring below ~36px. Never render 5 segments at icon size.
6. Transparent centre + no shadow. Replaces the old gradient-cube avatar across feed-item, profile,
   list icons.

## Status
Direction confirmed; canonical avatar treatment. Supersedes the
`linear-gradient(135deg,paper-deep,sumi-4)+box-shadow` avatar in earlier mockups.
