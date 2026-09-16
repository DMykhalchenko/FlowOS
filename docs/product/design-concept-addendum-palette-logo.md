# Design Concept — Discipline Palette, Logo, Motion (addendum)

Trace ID: TRC-DESIGN-CONCEPT-001 (addendum)
Related: TRC-MASTERY-MAP-001, TRC-DESIGN-PHILOSOPHY-001
Status: Logo + motion SETTLED. Discipline palette settled as values; mapping settled (#5715).

---

## Why this addendum

`design-concept.md` defines the washi palette and system. This addendum adds
three things finalised in design exploration: the discipline (element) palette
for the mastery map, the final logo decision, and the motion stance. It does not
change the core washi tokens.

---

## 1. Discipline (element) palette — SETTLED values

Muted, washi-harmonised element colours for the competence map (see
`discipline-taxonomy.md`). Element names are INTERNAL — never shown in UI; only discipline
names and these colours surface.

### Light
```css
--wood:  #6f8a4e;   /* dynamic/flowing — Vinyasa, Flow, Mobility */
--fire:  #b25a42;   /* strong/expressive — Power, Dance, Hot */
--earth: #bb8a3e;   /* grounding/aligning — Hatha, Alignment */
--metal: #9a958c;   /* precise/structural — Pilates, Barre */
--water: #4a6075;   /* still/restorative — Yin, Restore, Meditation */
```

### Dark (slightly lifted)
```css
--wood:  #8ba566;
--fire:  #ca6e54;
--earth: #cf9f54;
--metal: #b0aaa0;
--water: #6a86a0;
```

### Rules
- These are **deliberately muted** so they never compete with functional colours
  (bamboo-green `--take` = action, ochre = warning). Functional colours are
  crisp; competence colours are watercolour.
- Element colours appear ONLY in the competence map / aura, never on controls.
- `--fire` is a clay/terracotta red, intentionally distinct from any destructive
  red, and destructive UI states do not use `--fire`.
- Saturation channel = Довіра (recognition); glow channel = repetitions
  (practice). See discipline-taxonomy.md.
- Aura behind avatar = blend of the practitioner's elements, bleeding into the
  page background. Static.

### Mapping
- The discipline → element mapping table is `config/disciplines/taxonomy.json`,
  assigned by the rule in discipline-taxonomy.md (OPEN #1 resolved by #5715).

---

## 2. Logo — SUPERSEDED

> **SUPERSEDED** — the brand mark is now the word **"flow"** (monoline brush, flowing `o`, `--take`, no kanji, no badge). See `brand-mark-wordmark-and-spinner-addendum-002.md` (TRC-BRAND-WORDMARK-001-A002) or `.claude/skills/frontend-ux/references/brand-mark.md`. Content below is historical.

The mark is a **static seal** bearing 忍 (nin / osu — perseverance, the spirit of
the long path).

- Bamboo-green (`--take`) rounded square, inner carved edge, 忍 in Mincho serif,
  `--ink-on-take` glyph colour.
- Ochre (`--ouchre`) variant for tenant contexts where green is the tenant primary.
- Sizes: 16 (favicon), 24 (nav), 32 (header), 64 (splash). Glyph stays legible
  at all sizes; small sizes use a lighter engrave tone for contrast.
- Reference: the `washi-logo-seal` washi mockup (忍 variant, retired).

### Explicitly NOT the logo (explored and rejected)
A coin with a sliding element-coloured highlight; a water-worn stone in a stream
of flow-lines; animated glints cycling mastery colours. These were explored and
set aside: the animation pulled attention and the elaboration competed with the
mark's quiet meaning. The exploration clarified *why* the static seal is right.
Element colours live in the competence map, not the brand mark — the two are
distinct visual roles and must not blur.

---

## 3. Motion — SETTLED stance

**The system is static by default.** (design-philosophy principle 4.)

- No animation on persistent elements: logo, mastery map, aura, nav, badges.
  Persistent motion pulls attention and creates low-grade discomfort over time —
  this was learned in exploration, not assumed.
- Motion, if introduced at all, belongs only to transient moments (a one-time
  load, a deliberate first-view reveal) and must respect `prefers-reduced-motion`.
- The competence map's richness comes from colour and composition, not movement.
- Landing-page entrance motion (already specified in design-policy.md) remains
  the one sanctioned place for tasteful scroll/entrance animation, because it is
  transient and not a lived-with surface.

---

## Reference mockups (retired)
- `washi-logo-seal.html` — final static 忍 seal + size scale
- `flowos-mastery-aura.html` — competence map + aura prototype (static reading)
- `washi-mobile.html`, `washi-profile-admin.html`, `washi-admin.html`

(Exploration mockups — coin, stone, stream, brush, animated glint — are NOT canon;
keep only if useful as a record of what was rejected and why.)

---

## OPEN — to discuss
1. Discipline → element mapping table (also in discipline-taxonomy.md).
2. Saturation/glow exact formulas (also in discipline-taxonomy.md).
3. Whether the aura uses all five element slots or only the practitioner's active
   disciplines (leaning: only active, to avoid muddiness).
