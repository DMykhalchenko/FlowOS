# FlowOS — Icon System Spec (Washi)

Trace ID: TRC-ICON-SYSTEM-001
Related: TRC-UI-SYSTEM-001 (§2 icons — this supersedes/expands it), TRC-DESIGN-PHILOSOPHY-001
Status: Style + density model SETTLED · full glyph set is a draw/build task

---

## Decision

Icons are **thin mono-line** (even contour, single stroke weight, rounded caps,
no fills, no variable weight) with **fine detail in the Moto / Material style** —
detail expressed through additional contours, not through stroke weight.

Crucially, detail density is an **optical-size scale**: each size tier is drawn
**separately** with detail tuned to that size. This is not "one drawing shrunk"
and not "one base + forced simplification" — each tier is a deliberate drawing.
(Same principle as Material Symbols' optical-size axis.)

This supersedes the brief icon notes in `archetypes.md` §2 (which assumed a
single simple line set). One style, one line weight, one glyph form per concept;
**detail count is the variable, set per optical size.**

### Why this style
- Thin mono-line is calm, quiet, reads at every size — right for a mobile-first
  product whose primary users (students) are on phones.
- Fine contour detail gives the "drawn by hand / sumi-e sketch" richness that a
  bare pictogram lacks — character without breaking legibility or adding a second
  style.
- An explicit optical scale means the small mobile sizes are *designed to be
  light and legible*, not degraded — protecting the primary audience.

Rejected along the way: engraved/gravure icons (two clashing styles, heavy on
mobile, illegible small); hanko/seal fills (busy in nav); brush variable-weight
(muddies at 16px); two-register engraved+flat (inconsistent). *(The style/density exploration эталони —
`washi-icon-style-options.html` / `washi-icon-detail-density.html` — are removed; the decisions
above are the record.)*

---

## Container shapes (accent family)

The glyph style above is independent of the **container** an icon may sit in. Three
thin-contour containers form one family, each owning a class of icon:

| Container | Owns | Mechanism |
|-----------|------|-----------|
| **squircle** (`border-radius:~33%`) | type / entity icons, in type colour | wrapper at call site (e.g. `FlowCalendar`) |
| **nebula / circle** | person / avatar | avatar wrapper |
| **crest** — thin ring (kamon / Style 4) | shell-chrome actions and standalone / empty-state lead icons | global `.s-crest` utility (`app.css`) |

`.s-crest` is a **1px `currentColor` ring** (a hairline tuned to the icon line weight — the
ring must not read heavier than the glyph strokes it wraps), **`padding`-only** (no width/height, so no
layout shift), **no fill**. The ring inherits the surface's text colour, so it follows
resting/hover/active state automatically (resting `--sumi-2`, focus/active `--take`).
Promoted from the post-MVP note in `_archive/ui/brand-assets-salvage-map.md` to in-MVP for
these slots (TRC-ICON-ADAPTER-001, issue #1785).

**Scope:** top-bar actions and empty-state / standalone lead icons. **NavDock keeps its
own bare treatment** — the bottom nav and the top-bar are allowed independent icon
designs; never force the ring onto data-dense list rows. The crest is a thin *ring*, not
the rejected hanko/seal *fill* (Style 3) — that rejection still stands.

---

## Optical size tiers

Three tiers, each drawn for its context. One glyph form, line weight constant.

| Tier | Px range | Detail level | Where |
|------|----------|--------------|-------|
| **Small** | 16–18 | Minimal — clean silhouette, only essential strokes | favicon-level, inline-with-text, dense mobile nav, badges |
| **Medium** | 20–24 | Moderate — key identifying details added | standard nav, list rows, buttons, tab bar |
| **Large** | 28–48 | Rich — full Moto-style fine contour detail | dashboard cards, hero, empty-state, accent/feature spots |

Rules:
- Same outer silhouette and recognisable form across tiers, so an icon reads as
  "the same icon" at any size.
- Line weight is constant in absolute terms (see below) — only the count of
  detail contours changes.
- Don't render the Large drawing at 16px (detail clogs); don't blow up the Small
  drawing to 40px (looks empty). Pick the tier by render size.
- Mid-points: render at the nearest tier's native size or step between Medium and
  Large with care; never invent a 4th tier ad hoc.

---

## Line & geometry rules

- **Stroke weight**: 1.5px at a 24px optical box (Medium). Keep the *absolute*
  stroke consistent — at 16px use ~1.3px, at 40px ~1.75px, so the line looks the
  same weight optically, not scaled. Use `vector-effect: non-scaling-stroke` or
  tier-specific source so weight doesn't balloon/shrink with the box.
- **Caps/joins**: round, round. Always.
- **Grid**: 24px base viewBox, 2px padding (live area 20px). Snap to whole/half
  units where possible for crisp rendering.
- **Corners**: gentle radii on rectangles (rx ~2 at 24) — washi softness, never
  sharp.
- **No fills** by default (line only). Exception: the *active* state in nav may
  add a faint `--take-lo` fill behind/within the line (the standard
  line→subtle-fill active pattern), not a solid silhouette.
- **Colour**: `stroke: currentColor` — icon inherits text colour by context
  (`--sumi-2` default, `--take` active, etc.). No hard-coded colour, no element
  colours in icons.
- One optional accent detail (a single dot or tick) may use `--take` sparingly
  for a glyph where it adds meaning — restrained.

---

## Required glyph set (by module — closes the gaps seen in the build)

The current build shows generic/placeholder icons and a `+`-in-circle fallback on
several nav items (Notifications, Memberships, Payments, Content Hub). Those are
placeholders, not real module icons. The set below is the authoritative list;
every nav item gets a real, meaningful glyph.

```
Shell / nav:
  dashboard        (2×2 grid of rounded squares)
  search, menu, close, chevron (l/r/u/d), back-arrow, plus, filter, more (⋯)
  theme-toggle (sun/▮), settings (gear), share

Modules (nav + cards):
  CRM / clients     (person + shoulders; Large adds face hint)
  schedule          (calendar; Large adds day-dots + event block)
  bookings          (list/ticket; Large adds rows + check)
  attendance        (check-in; person + check)
  memberships       (card/pass; Large adds visit pips)   ← replace the + fallback
  payments          (card; Large adds two coins + line)  ← replace the + fallback
  notifications      (bell; Large adds clapper + ring arc) ← replace the + fallback
  content-hub       (page/doc; Large adds text lines)     ← replace the + fallback
  gamification      (trophy/star; Large adds base + shine)
  shop              (storefront/bag; Large adds awning + door)

Trust / mastery:
  trust             (seal/ring + check — echoes the 忍 seal motif; NOT the logo)
  milestone-step    (stepped mark)
  discipline-tag    (tag)
  (mastery competence colours are NOT icons — they live in the aura/map)

Booking / scheduling detail:
  clock, spots/seat, waitlist, recurring, duration, room/space, location-pin

Membership / payments detail:
  visit, renew, expiry, receipt, refund, payment-exception

Editor (content hub):
  bold, italic, h1, h2, link, image, publish, draft

Status (paired with text, never colour alone):
  success-check, warning-triangle, info, error, forbidden, pending

Role icons (header account menu, #2653; redrawn #4798 from the owner's own reference drawings,
kept as the эталон at `components/FlowIcon/reference/role-*.png`) — the shared motif is a PERSON
IN PRACTICE. Each facet is the same body in a different posture, and what surrounds it says what
the facet is responsible for:
  role-teacher      (a seated figure, hands joined at the chest, under a double halo arc — the
                     one who holds the practice; the arcs are attention radiating from the seat)
  role-student      (a standing figure in tree pose — the one who practises; the only asymmetric
                     glyph of the three, because balance is the posture being held)
  role-host         (the same seated figure under a gable roof — Host is responsibility for a
                     PLACE (page-canon §6c B): the figure does not change, a room appears around
                     it. The roof is what the эталон's four arrows are DOING — their tips step
                     down from the tall inner pair to the shorter outer one, and that stepped
                     profile is a pitch. Drawn as loose arrows the glyph reads as a picket fence
                     and the pitch is the first thing lost at 16px, so the roof carries it at
                     every size and the arrows return underneath at lg)

Supersedes the light motif of #2691/#2692/#2828 (flame-in-palm, flame-near-head, lighthouse).
That family read as three light sources; this one reads as one person in three relations to a
practice, which is what the facets actually are.
```

This set grades in ONE DIRECTION ONLY, which is not how the rest of this file works and is the whole
legibility decision:

- **The silhouette is identical at every tier.** Head, body, posture, halo, arrows — what you see at
  16 is what you see at 48, and nothing is ever taken away as the icon gets smaller.
- **Large (≥28px) ADDS the эталон's interior detail on top of it** — the joined hands inside the
  seated body, the raised arms across the student's shoulders, the rising arrows under role-host's
  roof. It may never remove or move anything.

The first #4798 draft rendered that detail at every tier and was rejected on sight. The reason is
measurable rather than a matter of taste: the motif is ~3 grid units wide, which is under 2px at
Small, so it does not read as a hand — it fills the body in as a smudge and takes the silhouette
down with it. At 40–48px, where the icon leads an empty state, it is the detail that makes the
posture legible as *anjali mudra* rather than a shape.

`RoleIconTests` holds all of this, because nothing in the component does: an `@if` moved one tier
down compiles, renders and looks correct at 24 while bringing the smudge back at 16.

Deviations from the эталон that hold at every tier, each for legibility, not taste: one halo arc
rather than two (2.5 units apart is 1.7px at 16 — they merge); role-host states the arrows' stepped
profile as an actual roof and brings the arrows themselves back only at lg; the student's standing
leg is a single stroke rather than an outlined limb (two lines 2.8 units apart merge into one bar
below ~20px).

---

## Active / state behaviour

- Default: line in `--sumi-2` (or contextual text colour).
- Active (nav): line in `--take` + optional faint `--take-lo` fill within the
  shape. Standard line→fill active pattern.
- Disabled: line in `--sumi-4`.
- Status icons always pair with text/label — never communicate state by colour or
  icon alone (accessibility-responsive.md).

---

## Build approach (for Claude Code)

Drawing ~40 glyphs × 3 tiers by hand is large but bounded. Recommended path:

1. **Decide source**: either (a) draw the set from scratch on the 24px grid in the
   rules above, or (b) start from a libre fine-detail line set with the right
   character (e.g. an OFL Material-Symbols-like or detailed line set) and adapt to
   the washi rules (weight, radii, currentColor, three optical tiers). (b) is
   faster and consistent; (a) is more bespoke. Either way the THREE-TIER optical
   model and the rules above are the contract.
2. Build each glyph at the **three optical tiers**; verify by rendering headless
   at 16 / 24 / 40 on both `--paper` and sumi backgrounds (Claude Code has the
   render loop to self-check, like the logo task).
3. Ship as an **icon component** that picks the tier by requested size
   (`<FlowIcon name="schedule" size="sm|md|lg" />` → loads the matching tier
   source), `stroke: currentColor` so colour/theme/active states are free.
4. Output an SVG sprite or per-tier SVGs under `forge/brand/icons/`.
5. First priority: the nav module set (closes the `+`-placeholder gaps visible in
   the current build) at Small+Medium tiers, since nav is everywhere.

Constraints:
- Static. No animation on icons.
- currentColor only; no baked colours; no element/discipline colours.
- Three optical tiers are mandatory — do not ship one-size-shrunk.

---

## Updates / supersedes
- `archetypes.md` §2 (icons): replace the single-set description with this
  three-tier optical mono-line model; keep §2.4 rules (icon+label, status by
  colour+text, etc.) — still valid.
- `claude-code-handoff.md`: add the icon build task; flag that current build uses
  placeholder/`+`-fallback icons to be replaced.

## References
- `docs/ui/archetypes.md` §2 — prior icon notes (superseded here on style/density)
- `docs/product/design-philosophy.md` — restraint, stillness (icons static)
- `docs/ui/contracts/accessibility-responsive.md` — status not by colour alone, touch sizes
- *(historical, file removed)* washi-icon-style-options — five styles compared (mono-line chosen)
- *(historical, file removed)* washi-icon-detail-density — detail tiers compared (per-size density chosen)
