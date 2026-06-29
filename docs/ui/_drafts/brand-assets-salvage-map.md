# brand-assets — salvage map (what to keep, what to archive)

Trace ID: TRC-UI-BRANDASSETS-SALVAGE-001
Status: DECIDED (owner 2026-06-21). `docs/ui/brand-assets/` holds an EARLIER washi v2 ("bamboo")
exploration — light+dark themed, grain texture, profile/admin/mobile/landing/icon/logo studies.
Some of it is excellent and should feed the current shell/feed package; some conflicts with decisions
already made (trust = light, no numbers, no Щаблі; lines rejected) and must be archived, not used as
эталон. This doc records the per-file verdict so a fresh session doesn't mistake a stale screen for
canon. Related: TRC-FEED-VOCAB-001, TRC-AVATAR-OUROBOROS-001, TRC-ICON-ADAPTER-001, TRC-SHELL-001,
trust-economy.md (light model).

---

## What to SALVAGE (extract the principle, not the whole screen)

1. **light + dark token pairs.** The feed/shell package (mockups 13–19) is light-only. brand-assets has
   full `.washi-light` / `.washi-dark` token sets. ADOPT both themes into the design system. Reconcile
   ochre: brand-assets uses `--ouchre:#b87333`; the feed package uses `--el-earth:#b6852f` — pick ONE
   (feed package value is the more recent), don't ship two ochres.
2. **Aura disc — radial gradient under the source** (`.m-disc` / `.hero-disc` in washi-mobile /
   washi-profile-admin): `radial-gradient(circle, var(--take-lo) 0%, transparent 70%)` placed behind the
   avatar. This is the LIGHT MODEL made concrete (light emanating from the source, dissolving into paper,
   no edge) AND it is pure rgba-radial — it sidesteps the color-mix-in-gradient blank bug. This likely
   RESOLVES the deferred aura-render problem (the mask+blur+opacity approach that didn't render). Adopt
   as the avatar/profile aura technique. Discipline colour replaces `--take-lo` per person.
3. **Profile hero block — vertical, centred** (`.m-hero`): avatar (centred) → name (serif) → disciplines
   with `·` separators → meta (location + badge) → brush-divider. Use this for the PROFILE CARD (a person
   page), where vertical centring reads better than a horizontal row. NOT for the feed-item (that stays
   the accent-tuning-fork composition, TRC-FEED-VOCAB-001). "не все ж горизонтально."
4. **Avatar circle** (ochre thin contour, serif initial, soft ring shadow): consistent with
   person-accent = circle (interim) → ouroboros later. Good interim treatment.
5. **Grain texture** (SVG fractalNoise, multiply on light / overlay on dark): the paper feel. Adopt as an
   optional surface utility; keep it cheap on mobile/weak-Android (it's a static data-URI, fine).
6. **Zen Antique numeric font** (`--num:'Zen Kaku Gothic Antique'`): for numerals (times, counts, money).
   Adopt into the type system alongside Zen Kaku Gothic New (sans) + Zen Old Mincho (serif/title).
7. **Brush divider + section-label with a short take tick** (`::before` 14×2px bar): small, on-language
   detail; reuse for section headers.

## What to ARCHIVE (conflicts with decided model — do NOT use as эталон)

- **"Щабель N · NNN Довіра" badges** (washi-mobile, washi-profile-admin, washi-admin): numeric trust +
  tiers. REJECTED — trust is light, no numbers, Щаблі removed (trust-economy.md, TRC-TRUST-3CONTRIB-001).
  If the hero is reused, drop/replace this badge with a non-numeric aura/discipline cue.
- **Gamification leaderboard** (points / streaks / "🔥 14 day streak" / "+240"): competitive numeric
  gamification. Conflicts with the light model and "no numbers, no negative signals." Gamification is a
  system layer, not a points table.
- **Horizontal class-card** (`.m-class` / `.class-card`): the old list-item card. Superseded by the
  feed-item composition law (accent tuning-fork + role-stripes). Keep only as a booking-list REFERENCE,
  not as the card.
- **flowline studies** (`washi-flowline-hidden-ends.html`, `washi-flowline-weave-tier2.html`): the
  decorative flow-lines — REJECTED earlier (the line is never load-bearing). Archive.
- **landing studies** (`washi-landing-decarded.html`, `washi-landing-wave-hero.html`): superseded by
  `_mockup-00-landing.html` (owner-approved). Archive as reference.
- **engraved-icon register** (`washi-icon-registers.html`, `washi-icon-detail-density.html`): a separate
  heavier icon direction (engraved/seal depth). Not the chosen path — icons are Solar for MVP, custom
  kamon/crest later (TRC-ICON-ADAPTER-001). Archive as exploration.

## Icons — already decided (see TRC-ICON-ADAPTER-001)

`washi-icon-style-options.html` is the style picker. CHOSEN: **Solar for the MVP** (via the adapter).
The **crest container** (style 4 — silhouette in a thin ring) is **promoted to shell slots now**
(top-bar + empty-state / standalone lead) as the global `.s-crest` ring — see icon-system-spec
§Container shapes (issue #1785). It rhymes with the ouroboros ring and the type squircle; NavDock keeps
its own bare icons. The **custom-drawn washi glyph set** in that style remains the **post-MVP meta** —
keep `washi-icon-style-options.html` as its reference; do NOT draw a custom set now.

## Logo / wordmark (brand, not UI patterns)

`washi-logo-seal.html`, `washi-logo-gyosho-directions.html`, `washi-wordmark-flow-draft.html`: brand-mark
explorations (the 忍 seal, gyōsho directions, wordmark). Keep as BRAND reference (not UI components);
the seal already appears as the brand glyph in headers. No conflict; leave in brand-assets or move under
a brand/ reference folder.

## Net action
- Extract salvage items 1–7 into the design system / relevant TRC docs (themes, aura disc, profile hero,
  grain, numeric font) when the shell/feed package is implemented.
- Archive the conflicting screens (Щаблі/leaderboard/horizontal-card/flowline/landing/engraved-icons) to
  `docs/ui/_archive/` so they're out of the эталон path but not lost.
- Keep logo/wordmark + icon-style-options as reference.
- The verification session must NOT grade against brand-assets screens — эталон is the 13–19 package +
  the TRC docs. brand-assets is a source of salvage principles only.
