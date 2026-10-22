# FlowOS — Design Concept (Washi)

Trace ID: TRC-DESIGN-CONCEPT-001
Supersedes: prior Linux-Mint/GTK palette concept (same Trace ID, replaced 2026-06)
Related: #163, #164, #324, #327

---

## Design philosophy

FlowOS draws its visual language from Japanese woodblock and ink-wash (sumi-e)
painting on washi paper. This is not decoration — it resonates with the product's
core: the practitioner's path, discipline, earned reputation (Намір → Щабель →
mastery). The aesthetic of patience, restraint, and the long path fits the
trust-economy at a conceptual level.

Two surface layers share one token system and express it through light or dark:

| Layer | Owned by | Character |
|-------|----------|-----------|
| **Platform** | FlowOS | The tool teachers and studio admins log into. |
| **Tenant** | Each teacher/studio | What end clients (students) see. |

The platform is invisible to end clients — students see the practitioner's or
studio's brand.

**Two themes, one painting:** Light is aged washi paper in daylight. Dark is the
same paper soaked in ink at night — not a generic black inversion. Text in dark
mode is warm paper-tone, never pure white. The palette stays earthy in both.

---

## Audience → platform priority

| Audience | Primary device | Design priority |
|----------|---------------|-----------------|
| **Students** | Mobile browser | **Mobile-first, mandatory.** Frequent short sessions: discover, book, check. |
| **Practitioners** | Tablet / laptop | Desktop/tablet-first, must not break on mobile. |
| **Studios** | Laptop / desktop | Desktop-first admin density. |

Rule: **tenant-facing surfaces** (practitioner public page, booking flow, client
area) are designed from the phone up. **Admin surfaces** (gamification, content
hub, schedule) are designed from tablet/desktop, but remain usable on mobile —
a practitioner may glance from a phone.

---

## Palette — Washi

Derived from a tiger-on-silk woodblock painting: ochre earth, sumi ink, and
living bamboo green. The primary action colour is bamboo green (竹 take) — a
natural, muted green, never neon. Ochre is the warm secondary, drawn from the
tiger's coat.

### Light theme (和紙 washi — aged paper, daylight)

```css
/* Paper surfaces — warm, never stark white */
--paper:      #e8ddc8;   /* page base */
--paper-1:    #eee5d3;   /* raised cards, panels */
--paper-2:    #f3ecdd;   /* inputs, highest surface */
--paper-deep: #dccdb2;   /* sidebar, recessed, dividers */

/* Sumi ink — text */
--sumi:   #2a2620;   /* primary text */
--sumi-2: #574f43;   /* secondary */
--sumi-3: #6a6153;   /* tertiary, captions */
--sumi-4: #b3a68d;   /* faintest */

--line:   rgba(42,38,32,.10);   /* hairline */
--line-1: rgba(42,38,32,.18);   /* emphasized */

/* 竹 take — bamboo green — PRIMARY action, life, trust */
--take:      #5e7a3f;
--take-hi:   #6e8c4a;   /* hover */
--take-lo:   rgba(94,122,63,.13);    /* fills, active nav, tier badge */
--take-glow: rgba(94,122,63,.22);    /* CTA glow */

/* 黄土 ouchre — warm SECONDARY, the tiger's coat */
--ouchre:    #b87333;
--ouchre-hi: #c9843f;
--ouchre-lo: rgba(184,115,51,.13);   /* top-3 ranks, streaks, "few spots" */

--ai:    #3a5466;   /* 藍 indigo — info accent, rare */
--ai-lo: rgba(58,84,102,.1);
--sakura:#c08a7a;   /* faded soft accent, rare */

--ink-on-take: #181712;   /* text on bamboo-green buttons */
--grain-opacity: 0.5;
--grain-blend: multiply;
```

### Dark theme (墨 sumi — ink-wash, night)

```css
--paper:      #181712;   /* sumi-soaked paper */
--paper-1:    #201d17;
--paper-2:    #28241d;
--paper-deep: #12100c;

--sumi:   #ebe2cf;   /* warm paper-tone text, NOT white */
--sumi-2: #aea48c;
--sumi-3: #9a917f;
--sumi-4: #504a3e;

--line:   rgba(235,226,207,.08);
--line-1: rgba(235,226,207,.14);

--take:      #88a55f;   /* bamboo lightens at night */
--take-hi:   #9bb872;
--take-lo:   rgba(136,165,95,.14);
--take-glow: rgba(136,165,95,.20);

--ouchre:    #c98843;
--ouchre-hi: #d89a52;
--ouchre-lo: rgba(201,136,67,.14);

--ai:    #6a8aa0;
--ai-lo: rgba(106,138,160,.12);
--sakura:#c08a7a;

--ink-on-take: #181712;   /* dark ink text on light bamboo buttons */
--grain-opacity: 0.35;
--grain-blend: overlay;
```

### Colour role logic

The palette is **earthy and harmonious**, not contrasting. Bamboo green and
ochre are neighbours on the warm spectrum — they never fight (as vermilion and
green would).

- **竹 bamboo green** = life, action, trust → primary buttons, active nav,
  tier/trust badge, primary CTA, "spots available", delta chips
- **黄土 ochre** = warmth, the human, energy → avatar borders, top-3 ranks,
  streak indicators, "few spots" warnings, secondary accent
- **墨 sumi** = structure → all text, the painting's ink strokes
- **paper** = warm foundation → all surfaces

Tenant colour injection: a tenant may override `--take` with their own primary.
Must pass WCAG AA against paper (light) and sumi (dark). Ochre is a
platform-level warmth signal and is not overridden.

---

## Typography

```css
--sans:    'Golos Text', 'Zen Kaku Gothic New', system-ui, sans-serif;      /* UI, body, labels */
--display: 'Cormorant Garamond', 'Zen Old Mincho', Georgia, serif;          /* names and titles */
--num:     'Golos Text', 'Zen Kaku Gothic Antique', system-ui, sans-serif;  /* numbers, metrics, IDs */
```

Usage:
- **Cormorant Garamond (`--display`)** for names and titles of entities in a hero,
  sheet titles and page titles (D12-H1). Replaces the Mincho serif.
- **Golos Text (`--sans`)** for all UI, navigation, body, list rows, metadata.
- **Golos Text with `tabular-nums` (`--num`)** for numeric values (points, counts,
  times, Довіра) — numbers keep their tabular clarity.

Scale:
- Display (metric values): 26–32px / 700 / -0.02em (num)
- H1 (name, page title): clamp(24px,3vw,30px) / 600 / -0.01em (serif)
- H2 (card titles): 15px / 500 (sans)
- Body: 14px / 400
- Body-sm (meta): 12–13px / 400
- Label (uppercase eyebrow): 11px / 600 / 0.1em / --sumi-3 (serif)

---

## Logo — the seal

> **SUPERSEDED** — the brand mark is now the word **"flow"** (monoline brush, flowing `o`, `--take`, no kanji, no badge). See `brand-mark-wordmark-and-spinner-addendum-002.md` (TRC-BRAND-WORDMARK-001-A002) or `.claude/skills/frontend-ux/references/brand-mark.md`. The `FlowOSSeal` (忍) component remains in use as the admin-shell legacy mark (#602), not the new brand mark.

The mark is a carved seal (印章) bearing the kanji **忍 (nin / osu)** —
perseverance, endurance. It is the "osu" spirit of the martial path: patience
and steady progress. This makes the logo a manifesto of the product's value, not
just a translation of the name.

```
[ 忍 ]  FlowOS
 seal    wordmark (Mincho serif)
```

Seal construction:
- Rounded square, bamboo-green background (`--take`), radius scales with size
- Inner carved edge: `inset 3px`, `1px solid rgba(255,255,255,.18)`
- Kanji 忍 in Mincho serif, `--ink-on-take` colour, centred
- Ochre variant (`--ouchre` bg) available for tenant contexts where green is
  taken by tenant primary

Sizes verified: 16px (favicon), 24px (nav), 32px (header), 64px (splash).
忍 stays legible at all sizes — single glyph was chosen over 押忍 (two glyphs
crowd small sizes) for exactly this reason.

---

## Texture — washi grain

Every surface carries a paper grain via inline SVG fractal noise:

```css
.surface::before {
  content: ''; position: absolute; inset: 0; pointer-events: none;
  background-image: url("data:image/svg+xml,...feTurbulence baseFrequency='0.7'...");
  opacity: var(--grain-opacity);
  mix-blend-mode: var(--grain-blend);
}
```

- Light: `opacity 0.5`, `mix-blend multiply` — ink-on-paper print feel
- Dark: `opacity 0.35`, `mix-blend overlay` — depth in the ink wash
- Mobile: raise `baseFrequency` to ~0.75 so texture reads at small scale

Brush-stroke dividers: a 1px line fading at both ends via
`linear-gradient(90deg, transparent, var(--line-1) 20% 80%, transparent)`.

The red-sun disc motif (woodblock convention) sits behind hero avatars as a soft
radial glow in `--take-lo`.

---

## Component conventions

### Surface hierarchy
Depth comes from warm tone steps + hairline borders, NOT drop shadows.
`paper-deep` (sidebar) < `paper` (page) < `paper-1` (cards) < `paper-2` (inputs).
Each level visibly distinct when adjacent. Every card gets a 1px `--line` edge.

### Buttons
- Primary: `--take` bg, `--ink-on-take` text, soft `--take-glow` shadow.
  Never neon. Never full-bleed slabs on mobile — max-width on CTA.
- Disabled/full: `--paper-deep` bg, `--sumi-3` text, no glow.

### Tier / trust badge
`--take-lo` bg, `1px --take` border, `--take` text, green dot. This is the
earned trust signal — clean and quiet, never loud. Shows aggregated signal only
(Щабель + Довіра total), never raw ledger.

### Status badges
- Published / active → `--take-lo` + `--take`
- Draft / neutral → `paper-2` + `--sumi-3`
- Scheduled / pending → `--ouchre-lo` + `--ouchre`

### Numbers
Always `--num` font. Metric value dominates its label ~3x visual weight.

---

## Mobile-first rules (tenant surfaces)

- Sticky bottom CTA with `padding-bottom: max(16px, env(safe-area-inset-bottom))`
- Touch targets ≥ 44px (buttons ≥ 38px min with padding to 44px hit area)
- Vertical stacking: meta rows stack, classes full-width, chips wrap
- Notch-aware top padding (~42px)
- Spacer above sticky CTA so content never hides behind it
- `prefers-reduced-motion`: no entrance animation on cards/hero

---

## Surface reference mockups

These surface reference mockups have been retired (the folder that held them was removed 2026-07-07):

| File | Surface | Viewport | Theme |
|------|---------|----------|-------|
| `washi-profile.html` | Practitioner public page | Desktop | Light + dark |
| `washi-mobile.html` | Practitioner page (student) | Mobile phone frame | Light + dark |
| `washi-admin.html` | Gamification leaderboard | Desktop | Light + dark |
| `washi-logo-seal.html` | Logo 忍 seal variants + sizes | — | Light + dark |

---

## What this deliberately rejects

- **Neon / acid green** — the prior mint `#87cf3e` was too electric; bamboo
  `#5e7a3f` is its disciplined replacement
- **Vermilion red as primary** — tested (朱), but red+green fights; rejected for
  the harmonious earthy bamboo+ochre pairing
- **Generic SaaS gradients, lotus/namaste clichés, jewelry-store luxury**
- **Pure black dark mode** — replaced by warm sumi-soaked `#181712`
- **Drop-shadow depth** — replaced by tone steps + hairlines
- **Cormorant/decorative serifs** — rejected here originally in favour of Mincho; **superseded by D12-H1 (DEC-194, DEC-199, owner 2026-10-21)**: Cormorant Garamond now sets names and titles (`--display`) and Golos Text the interface (`--sans`)

---

## References

- `docs/product/vision.md` — positioning, network model
- `docs/product/trust-economy.md` — Щаблі, Довіра, privacy invariants
- `docs/ui/pages/<route>/mockup.html` & `docs/ui/components/<Name>/mockup.html` — washi reference mockups (colocated per route/component)
- Source inspiration: Japanese tiger-on-silk woodblock painting (ochre/sumi/bamboo)
