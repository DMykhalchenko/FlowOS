# Avatar — nebula ring (discipline-light ligature)

> **Ratified evolution (2026-07, smith).** The RENDER has moved from the nebula arc + concentric
> tonal plateaus to a **discipline colour nebula**: colour emanates from behind a soft-edged core and
> weaves chaotically outward as smooth blurred filaments — saturated near the avatar, fading with
> distance, no visible dots, the avatar sitting *inside* the cloud (depth via a faint front haze). The
> **principle is unchanged** — the same axes drive it: intensity/richness ← practice, hue ← disciplines,
> saturation ← Довіра (trust-economy.md §Act Weight Model). Component: `FlowAvatar` (renamed from
> `FlowNebulaAvatar`; there is one avatar). The arc/plateau sections below are historical.
Trace ID: TRC-AVATAR-001
Status: DIRECTION CONFIRMED (owner 2026-06-19). Component spec for the feed-item / profile avatar.
Mockup: `docs/ui/_mockup-14-avatar-nebula.html`. Related: TRC-FEED-VOCAB-001, design-philosophy aura
(2 axes: saturation←Довіра, glow←practice), light model, trust-economy.md (+1 mastery base per event).

---

## Concept

The avatar is NOT a filled "tile" (the old PowerPoint-cube look — diagonal gradient + box-shadow — is
rejected). It is a **plain open ring (nebula)** drawn around the name's first letter, carrying the
person's discipline-light. Transparent centre; the card background shows through. The ring is the first
object in the group and **sets the composition height**.

## Geometry (owner)

- **First letter of the name sits INSIDE the ring** — the ring frames the letter.
- The ring is an **open circle** (a gap = nebula: it never quite bites its own tail = practice is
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

## Persistence — where the practice axis actually comes from (DEC-077, #4008)

The Growth section above says the ring lengthens with events. This section says where that number
lives, because it used to live nowhere: the aura's practice axis was **approximated at render time**
from a live occurrence-history query, and a discipline with no conducted occurrence yet got no weight
at all (#4005).

**Mastery is a persisted counter, and it is NOT the Довіра ledger.** `DisciplineMastery`
(Practitioner module, `IPlatformOwned`, one per `PlatformActorId`, sibling to `TrustLedger`):

- **Per (actor, discipline) units.** Additive, ascending only.
- **Base grant on declaration** — a newly declared discipline carries weight *immediately*, before any
  event, worth **one event**.
  > It is deliberately **not** the `26` of `FlowAvatar`'s Ambient floor, which #4008 originally specified.
  > There, `26` is a floor on the single **global** `Practice` scalar that sets filament count; here the
  > value is an **additive per-discipline** term inside a *proportional* blend, where 26 units means
  > "26 completed events". Carried across, it made two declared-but-unpractised disciplines (52) outweigh
  > twenty genuinely conducted occurrences (46) — so the dominant element named a discipline the person
  > had never practised. A declaration is worth one event: enough to be visible, not enough to outvote
  > real practice. `FlowAvatar`'s own global floor still renders the novice cloud.
- **+1 per completed event** in that discipline, driven by an `IOutboxEventHandler` on
  `OccurrenceSealed` — the first outbox consumer any Attendance event has ever had. Every *present*
  participant is credited whatever their role: the teacher practised the class they ran, the student
  practised the class they attended.
- **Idempotent on the occurrence and the practice.** A class of several parts credits each DISTINCT practice of its parts once (DEC-384: «віньяса 30 + віньяса 30» is one visit of
  віньяса). Outbox delivery is at-least-once, so each credit is a
  `MasteryOccurrenceCredit` row behind a **unique index on (actor, occurrence, practice)**. The guarantee is the
  index, not a read that precedes the write: two concurrent deliveries can both observe "not yet
  credited", and only the database can refuse the second. Without it, a redelivered event silently
  inflates a persisted number nothing can recompute.
- **No decay, no negative, no removal.** Withdrawing a *declaration* removes the claim, never the
  practice — mastery is "height reached" (RES-007). The aura reflects that: a withdrawn discipline that
  was never practised leaves the blend, while one that *was* practised keeps its weight.
- **The counter supplies magnitude, not membership.** It is role-blind — every present participant is
  credited, teacher and student alike — so the profile hero uses it only for disciplines that surface
  already shows. Otherwise a teacher who attends another discipline as a student would see it appear on
  the hero that is meant to say what they *teach*.

**Why it is not a ledger entry**, since this is the obvious-looking design and it is wrong twice over:

1. RES-007 — "Mastery and trust are different in kind and must never be merged in one mechanism." This
   is the same conflation that got Щаблі removed from the trust ledger.
2. The trust ledger forbids exactly this producer: an append needs a human signaller, never a system or
   background principal (`trust.system_actor_prohibited`, invariant 3). A background consumer of a
   sealed occurrence is a background principal.

Довіра's role is unchanged: it remains the **saturation** multiplier (`Trust`, 0..1), still
forced-neutral pre-community (INV-TRUST-008 / DEC-027). The ledger's own invariants — no decay (§1),
non-negative (§5), immutable (§6) — scope the ledger alone and are untouched by this counter.

> ~~**Two things this section does NOT yet deliver**: the **render cache** (#4016) and **seed
> determinism** (#4015).~~ **Both delivered** — #4015 replaced the process-randomized
> `string.GetHashCode()` seed with a fixed FNV-1a fold, and #4016 added the render cache described
> immediately below. The determinism fix came first on purpose: caching a render that changes on every
> restart caches nothing durable, and a cache would have hidden the drift behind a process-lifetime hit.

## Render cache (#4016)

The nebula is a **pure function of its inputs** — deterministic since #4015 — and there is one avatar per
feed row, so the same Random walk was recomputed identically on every render: up to 160 filament paths of
~30 points each, plus 11 haze circles. The procedural output is now produced once and reused.

**What is cached.** The builder's whole output — the formatted filament paths and haze circles
(`NebulaRender`) — held in a bounded, process-owned `MemoryCache`
(`Components/Shared/Nebula/FlowAvatarNebulaCache.cs`), registered as a singleton. A hit returns the
previous result and **runs no RNG at all**; the Random walk is entered on a miss only. Owned by the
feature rather than taken from an application-wide cache, following `GeoSuggestionCache` (#3537) — avatars
are the highest-cardinality thing the app caches, and the shared cache has no size limit. Entries are
sized by their **filament + haze count**, not counted flat, because a 160-filament hero entry costs ~30x
a 5-filament feed-row one and a flat count would let a page of heroes hold thirty times the memory the
bound claims.

**Invalidation is content-addressed, not evented.** The key carries every input the builder reads, so a
changed input yields a *different* key and the superseded entry can never be served. There is no window
in which a mastery increment, a discipline change or a rename shows the old nebula, and no subscriber to
forget to wire; the orphaned entry is then ordinary garbage, which the size bound and a 12h TTL collect.

**The key is wider than the seed, and that is the whole correctness point.** The RNG seed is
(initial, discipline *keys*, `Practice`) — but the geometry also varies with the discipline **weights**
(the weighted colour draw), `Trust` (stroke and haze opacity), `CorePortion` (the filament start radius
and haze spread) and the `Ambient` / icon-size mode. Keyed on the seed alone, a 140px hero and a 32px feed
row for the same person collide and one renders the other's nebula. `Size` itself is deliberately *not* in
the key — it enters only through the icon-size threshold, so every above-threshold size shares one entry,
which is where the hits come from.

**Privacy.** The key holds the avatar's single **initial**, never a display name. That is what makes one
process-wide instance safe to share across users, and it is the precondition to preserve if the cache is
ever made distributed (the tenant/role note on #4016).

## Size degradation

> **Superseded by the nebula redesign (2026-07, smith) — the ring/arc geometry below no longer exists**
> (see the file-level note at the top). The *intent* carried forward: below ~36px, degrade to the
> dominant discipline colour only, less complexity. Current implementation:
> `docs/ui/components/FlowAvatar/spec.md` (API table, `Size`) + `component-canon.md` §7 (#4006).

One path, different radius (historical, ring model):
- large (≈64px) = full arc with discipline segments + tapered head;
- medium (≈48px) = arc, lighter taper;
- small (≈30px, e.g. stack/type list icon) = thin arc in the **dominant discipline colour only**, no
  segments, no taper. Letter shrinks with it.

## Aura glow behind the avatar — concentric tonal plateaus (owner 2026-06-21)

Separate layer from the nebula ring. The ring is the lettering (contour + glyph); the **aura glow** is
the soft light radiating from the avatar as a source, sitting BEHIND it (z-index below the disc). Two
distinct things — don't conflate: ring = the drawn ligature, glow = the radiant field under it.

**Principle — grain/edge via tone, not line (VS Code zone-join principle, see TRC-UI-LIGHTNESS-001).**
The glow is built from **concentric tonal plateaus**, NOT from stroked circles. No `stroke`, no drawn
rings. Light proves itself as a **shift of plane tone** dissolving into the paper. Likewise the avatar
body is a **disc a shade off the background** (lighter on dark, deeper on light) with **no border** — the
edge reads as a change of plane, not a drawn outline.

**Target intensity = between "pure tonal" (A) and "pronounced shelves" (B), nearer A** (owner pick): soft
tonal plateaus — rings are *felt*, not read as bands. Implemented as a single `radial-gradient` with
paired stops (a short plateau then a gentle step). Pure rgba stops at fixed positions → renders reliably;
this CLOSES the long-standing aura-render bug (the old mask+blur+opacity approach that wouldn't paint).

Reference mockup: `docs/ui/avatar-aura-final.html` (also `-mid`, `-tonal`, `-rings` for the exploration).

Tokens / values (washi):
- disc (no border): dark `--disc:#1d1a13` on `--paper:#15130e`; light `--disc:#ded2b9` on `--paper:#e8ddc8`.
- glow colour = the person's dominant discipline rgb (earth 182,133,47 / take 94,122,63 / water 63,107,143 /
  fire 194,96,62 / metal 154,154,154). On dark use the brightened discipline rgb.
- glow = `radial-gradient(circle, <c,a0> 0%, <c,a0'> 24%, <c,a1> 33%, <c,a1'> 44%, <c,a2> 54%, <c,a2'> 62%,
  transparent ~75%)` where the paired alphas form soft plateaus.
- **intensity = practice/light** (more practice → brighter, wider). Three reference sets:
  - weak (початок): a0≈.14 → … → transparent 73%
  - mid (практика, default): a0≈.22, .20/.13/.115/.06/.05, transparent 75%
  - strong (майстер): a0≈.30, .27/.18/.16/.09/.07, transparent 78%
- relationship to the two aura axes: glow brightness/width ← practice (glow axis); discipline hue ← which
  disciplines. Saturation←Довіра still applies as the colour's saturation.

Contrast floor (weak Android): the disc-vs-paper tonal step and the innermost glow plateau must stay
above the visible threshold on a poor screen. If A-level pure-tonal disappears on device, step toward B
(slightly stronger plateaus) rather than adding a line. Content/letter is always full contrast.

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
7. **Aura glow is a SEPARATE layer** behind the disc (own element / pseudo-element), not part of the SVG
   ring. Props: dominant-discipline rgb + intensity (weak/mid/strong from practice). Pure `radial-gradient`
   tonal plateaus, no stroke; disc has no border (tone-only edge). Default intensity = mid. Honour the
   weak-Android contrast floor. This is the canonical aura render — do NOT reintroduce mask+blur+opacity.

## Wu Xing suppression rule

The five-element system (Wood / Fire / Earth / Metal / Water) is an **internal token mechanism only**.
Its names must never appear in user-facing text, labels, ARIA attributes, or any DOM-visible string.

- CSS custom properties (`--wood`, `--fire`, `--earth`, `--metal`, `--water`) are named for developer
  clarity; they are not UI vocabulary.
- Discipline chips, aura colours, and ring segments are coloured by element silently — no label is shown.
- When grouping disciplines for display (picker, profile), use only the discipline name itself.
  Do not show element group headings ("Wood", "Fire", "Земля", "Вогонь", etc.).
- Localization keys `Onboarding.Element.*` are deprecated and must not be added back. Neither is any
  other element-named key: `Directory.Element.*` shipped as visible filter labels and was removed as a
  bug (#4007), and `Discover.FilterByElement` outlived the UI that read it (#3880).

Two guards enforce this, and each catches what the other cannot:

- `PractitionerDirectoryPageTests.Markup_NeverExposesAnElementName()` — no element name in the rendered
  markup of the discipline filter. Sees only the surface it renders.
- `ElementVocabularyResxGuardTests.NoResourceKeyNamesAWuXingElement()` — no element-named key in any
  `.resx` under `src/` or `tests/`. Catches a string that is *not yet* rendered, which is exactly how
  `Discover.FilterByElement` survived unnoticed for months after its page was rewritten. It reads keys,
  not values, and does not see element words hardcoded in a `.razor`/`.cs` literal — the markup guard
  above is what covers those, and only for the surface it renders.

Renaming the elements to non-Wu-Xing terms does **not** lift this rule: a heading that maps 1:1 onto the
element clusters is an element group heading whatever it is called. This was asked in #3880 (owner
decision 2026-08-11, proposing Гнучкість / Сила / Стабільність / Точність / Плинність) and declined in
favour of the flat discipline list already shipped by #4007 two days later.

## Transient cooperative glow boost (concept — DEFERRED, owner 2026-06-24)

A future aura layer, distinct from the two permanent axes (glow←practice, hue←disciplines,
saturation←Довіра) and from the Довіра ledger. **Records the gap; not yet specced for build.**

Idea (owner): trust is used *as a motivator and a safety-fuse, kept within the actors of the act* —
surfaced only through the aura, never as a public number. On top of the permanent mastery glow:

- **Base minimum** glow from the start; **+1 mastery increment per completed event** in a discipline
  (the permanent practice axis — already canon above).
- **Event as an accumulator:** an event is created with a number = Σ of participants' contributions;
  it grows with the **outcome**, and settles when **all actors complete it** or the **close-deadline**
  passes. Within the event the colour is **held**, then granted as a **temporary** glow boost that
  **decays over time** and is **sustained by continued participation**. Cooperative collaboration for
  the participants' benefit yields a **bigger** shared result («3 + 3 ++++»), making positive-sum
  collaboration visibly rewarding.
- **Trust direction stays a separate axis.** A trust **decrease** is surfaced as a **one-time signal
  from the event** («this event changed someone's trust») — **anonymised, not attributed** to a named
  participant. The recipient never sees who.

**Constitutional boundary (no change here):** this is a transient *visual/ambient* layer. It does NOT
touch `trust-economy.md` invariants — the Довіра ledger stays **acts-only, no time-based decay (§1),
non-negative (§5), immutable (§6)**. Decay applies only to this transient glow boost, never to the
ledger balance. The strengthen/weaken **multiplier remains forced-neutral (M=1.0) pre-community**
(INV-TRUST-008 / DEC-027), so today the direction is **recorded intent**, not a balance change.

Open knobs for the future spec: decay horizon / half-life; exact «++++» amplification formula;
whether a decrease withholds part of the cooperative boost vs only emits the anonymised signal;
storage of the transient boost (derived vs persisted).

## Status
Direction confirmed; canonical avatar treatment. Supersedes the
`linear-gradient(135deg,paper-deep,sumi-4)+box-shadow` avatar in earlier mockups.
The transient cooperative glow boost above is a **deferred concept** (recorded, not yet built).
