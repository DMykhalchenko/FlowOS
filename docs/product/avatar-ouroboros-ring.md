# Avatar — ouroboros ring (discipline-light ligature)

Trace ID: TRC-AVATAR-OUROBOROS-001
Status: DIRECTION CONFIRMED (owner 2026-06-19). Component spec for the feed-item / profile avatar.
Mockup: `docs/ui/_mockup-14-avatar-ouroboros.html`. Related: TRC-FEED-VOCAB-001, design-philosophy aura
(2 axes: saturation←Довіра, glow←practice), trust-economy.md (+1 mastery base per event).

> NOTE: in the feed-item composition the accent slot currently uses a PLAIN centred circle in the
> discipline colour (the ouroboros geometry below — centring, gap-per-glyph — is not yet finished). The
> circle is the same shape the ouroboros will take, so the card does not depend on this being done.

---

## Concept

The avatar is NOT a filled "tile" (the old PowerPoint-cube look — diagonal gradient + box-shadow — is
rejected). It is a **plain open ring (ouroboros)** drawn around the name's first letter, carrying the
person's discipline-light. Transparent centre; the card background shows through. The ring is the first
object in the group and **sets the composition height** (it is the accent / tuning fork).

## Geometry (owner)

- **First letter of the name sits INSIDE the ring** — the ring frames the letter.
- The ring is an **open circle** (a gap = ouroboros: it never quite bites its own tail = practice is
  never finished).
- **Tapered stroke** (brush-stroke / mazok): thin tail → slightly thicker head. Implemented as a thin
  body arc + a short thicker head arc (round linecaps).
- The gap is **rotated so the two open ends continue the stroke of the letter** — ring + letter read as
  one piece of lettering (a ligature). The gap position is **glyph-dependent** (computed per glyph).
- Transparent background; no fill inside; no box-shadow. Depth comes from the light, not shadow.

## Light = discipline aura along the arc

- The stroke carries a **gradient of the person's disciplines** along the arc (earth #b6852f, fire
  #c2603e, metal #9a9a9a, water #3f6b8f, wood #5e7a3f). The avatar shows the **person's accumulated
  light**, NOT the discipline of the current event/card.
- Reuse the profile aura formula (2 axes). Dominant discipline = longer / brighter segment of the arc.

## Growth (owner)

The ring **lengthens with events** (the +1 mastery base per participation): novice = short arc, single
colour, large gap; practitioner = longer, 2 colours, smaller gap; master = near-complete circle,
multi-colour, gap minimal. The visible path IS the growth. Mastery-based, independent of the trust gate.

## Size degradation

One path, different radius: large (≈64px) = full arc + discipline segments + tapered head; medium
(≈48px) = arc, lighter taper; small (≈30px) = thin arc in the dominant discipline colour only, no
segments, no taper.

## CODE / IMPLEMENTATION FLAGS
1. SVG component, props: first-letter, discipline-distribution, size. Tapered open arc + gradient +
   centred glyph, transparent bg.
2. Gap end-points computed per glyph so the ends continue the letter's stroke.
3. Arc length / gap = function of accumulated mastery; colour distribution = function of the aura.
4. Tapered stroke = body arc (thin) + head arc (thicker), round linecaps.
5. Degrade to dominant-colour thin ring below ~36px.
6. Transparent centre + no shadow. Replaces the old gradient-cube avatar everywhere. Until the geometry
   is finished, the accent slot uses a plain centred circle of the same shape.

## Status
Direction confirmed; canonical avatar treatment. Plain circle is the interim accent; ouroboros drops
into the same slot when geometry is done.
