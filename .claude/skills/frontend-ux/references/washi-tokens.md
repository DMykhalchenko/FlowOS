# Washi Design Tokens

Sources: design-concept.md (TRC-DESIGN-CONCEPT-001), ui-system-spec.md (TRC-UI-SYSTEM-001)
Status: SETTLED values. Tenant may override --take with own primary (must pass WCAG AA).

---

## Palette — Light theme ([data-theme="light"])

```css
/* Paper surfaces — warm, never stark white */
--paper:      #e8ddc8;   /* page base */
--paper-1:    #eee5d3;   /* raised cards, panels */
--paper-2:    #f3ecdd;   /* inputs, highest surface */
--paper-deep: #dccdb2;   /* sidebar, recessed, dividers */

/* Sumi ink — text */
--sumi:   #2a2620;   /* primary text */
--sumi-2: #574f43;   /* secondary */
--sumi-3: #897e6c;   /* tertiary, captions */
--sumi-4: #b3a68d;   /* faintest */

--line:   rgba(42,38,32,.10);   /* hairline */
--line-1: rgba(42,38,32,.18);   /* emphasized */

/* 竹 take — bamboo green — PRIMARY action, life, trust */
--take:      #5e7a3f;
--take-hi:   #6e8c4a;   /* hover */
--take-lo:   rgba(94,122,63,.13);    /* fills, active nav, tier badge */
--take-glow: rgba(94,122,63,.22);    /* CTA glow */

/* 黄土 ouchre — warm secondary, tiger's coat. FILLS/LINES only — --ouchre is 2.82:1 on --paper,
   under AA for text and under even the 3:1 glyph bar. Foreground uses --ouchre-ink (#3590). */
--ouchre:     #b87333;
--ouchre-hi:  #c9843f;
--ouchre-lo:  rgba(184,115,51,.13);   /* top-3 ranks, streaks */
--ouchre-ink: #7e4e23;                /* warning/danger TEXT + icons, incl. on --ouchre-lo (4.54:1) */

--ai:     #3a5466;   /* 藍 indigo — info accent, rare. FILL/LINE tone. */
--ai-lo:  rgba(58,84,102,.1);
--ai-ink: #385163;   /* the TEXT twin — --ai is 4.58:1 on its own 18% wash, 3.05:1 there in dark (#3595) */
--sakura:#c08a7a;   /* faded soft accent, rare */

--ink-on-take: #181712;   /* text on bamboo-green buttons */
--grain-opacity: 0.5;
--grain-blend: multiply;
```

## Palette — Dark theme ([data-theme="dark"])

```css
--paper:      #181712;
--paper-1:    #201d17;
--paper-2:    #28241d;
--paper-deep: #12100c;

--sumi:   #ebe2cf;   /* warm paper-tone text, NOT white */
--sumi-2: #aea48c;
--sumi-3: #7b7261;
--sumi-4: #504a3e;

--line:   rgba(235,226,207,.08);
--line-1: rgba(235,226,207,.14);

--take:      #88a55f;
--take-hi:   #9bb872;
--take-lo:   rgba(136,165,95,.14);
--take-glow: rgba(136,165,95,.20);

--ouchre:     #c98843;
--ouchre-hi:  #d89a52;
--ouchre-lo:  rgba(201,136,67,.14);
--ouchre-ink: #d19a60;                /* lightened: dark --ouchre is 3.89:1 on its own wash (#3590) */

--ai:     #6a8aa0;
--ai-lo:  rgba(106,138,160,.12);
--ai-ink: #96acbc;
--sakura:#c08a7a;

--ink-on-take: #181712;
--grain-opacity: 0.35;
--grain-blend: overlay;
```

## Discipline palette (mastery map only — not general UI)

Light / dark — internal element labels, never shown in UI:
```css
/* The base tone is the PLANE, the aura and the line. FILL/LINE only. */
--wood:  #6f8a4e / #8ba566;   /* flowing — Vinyasa, Flow, Mobility */
--fire:  #b25a42 / #ca6e54;   /* strong — Power, Dance, Hot */
--earth: #bb8a3e / #cf9f54;   /* grounding — Hatha, Alignment */
--metal: #9a958c / #b0aaa0;   /* precise — Pilates, Barre */
--water: #4a6075 / #6a86a0;   /* still — Yin, Restore, Meditation */

/* The -ink twin is the LABEL (#3595). Same hue, lower lightness / higher saturation. On the 14% chip
   plane in light the base tones are 2.01-4.05:1 — the discipline's own name was the least readable
   word on the chip, and all five pass in DARK, so one theme never showed it. */
--wood-ink:  #4a5c34 / #8eb754;
--fire-ink:  #8d3d28 / #dc927d;
--earth-ink: #705325 / #daa149;
--metal-ink: #5b5750 / #b4ab9c;
--water-ink: #425669 / #8aa7c3;
```

## Colour role logic

- **竹 bamboo green** → primary buttons, active nav, tier badge, "spots available", delta chips
- **黄土 ochre** → avatar borders, top-3 ranks, streaks, "few spots" warnings
- **墨 sumi** → all text
- **paper** → all surfaces (depth = tone steps + hairline, no drop shadows)
- Tenant may override `--take`; must pass WCAG AA on paper (light) and sumi (dark)
- `--ouchre` is platform-level and is never overridden

## Theme switching

```css
[data-theme="light"]  → washi light token set
[data-theme="dark"]   → sumi dark token set
```
Default follows `prefers-color-scheme`. User override persists. Text in dark is warm paper-tone (`--sumi`), never pure white.

## Typography

```css
--sans:    'Golos Text', 'Zen Kaku Gothic New', system-ui, sans-serif;      /* UI, body, labels, list rows */
--display: 'Cormorant Garamond', 'Zen Old Mincho', Georgia, serif;          /* names and titles: hero names, sheet titles, page titles */
--num:     'Golos Text', 'Zen Kaku Gothic Antique', system-ui, sans-serif;  /* numbers, metrics, IDs */
/* --serif is retired (#8250, F-36): nothing uses it. */
```

| Role | Size | Weight | Tracking | Font |
|------|------|--------|----------|------|
| Display (metric values) | 26–32px | 700 | -0.02em | num |
| H1 (name / page title) | clamp(24px,3vw,30px) | 600 | -0.01em | serif |
| H2 (card title) | 15px | 500 | 0 | sans |
| Body | 14px | 400 | -0.01em | sans |
| Body-sm (meta) | 12–13px | 400 | 0 | sans |
| Label — section | 13px | 500 | 0.08em uppercase | num |
| Label — card / nav | 12px | 500 | 0.10em uppercase | num |
| Mono-num (inline) | 13px | 500 | 0.02em | num |

Rules: Mincho serif for names/titles/wordmark. Gothic sans for all UI/body. Gothic Antique for all numbers. Never scale font-size with viewport except H1 clamp.

**Labels are `--num`, not serif — owner ruling, #5858, and this line is the thing that was corrected.**
It read *"Label (eyebrow) = 11px / 600 / 0.10em uppercase / SERIF"* while every live consumer used
`--num`. When each shipped component diverges from canon in the SAME direction, the canon is the
likely stale party, and here it was. Three reasons, hardest first: `--serif` has no Cyrillic of its
own, so before #5855 a serif label fell through to whatever serif the visitor's OS had; even after it,
a serif at 11–13px in dark theme with a ~1px stem either disappears or smears, and uppercase-with-
tracking is the worst case for a serif because the extra spacing pulls apart details already weak;
and *role* — serif is the brand voice, the grotesque is utility, and a label is metadata. Move labels
to serif and the role split disappears.

Two sizes, not one, and the reason is the ratio to the heading each introduces: the section label sits
at 0.38 against a 34px `h2`, the card label at 0.71 against a 17px `h3`. Putting the card label on
13px would make it 0.87 — a label competing with the thing it labels. The wider tracking on the
smaller pair is optical, not decorative: uppercase Cyrillic needs more air than Latin at that size,
because Ж, Щ and Ю are denser than Latin capitals and collide sooner.

**`--num` is a misnomer for this use** — it is the *utility register*, not "the font for numbers".
`--meta` would describe it. That rename touches other call sites and is its own decision (#5858).

**Two of these families render Cyrillic from a different font than their name suggests**, via a `unicode-range` split in `radzen-theme.css` — the family name in the token is still the one to write, but the glyphs a Ukrainian user sees come from elsewhere, and a by-eye "is the right font loaded?" check will mislead you. `--sans` Cyrillic is served by **Onest** (#5003: Google's Zen Kaku Gothic New does not vary Є/є, Ґ/ґ, Ї/ї by weight). `--serif` Cyrillic is served by **Spectral** (#5855: Zen Old Mincho's own Cyrillic lowercase carries ~45% empty side-bearing upstream, so it is never shipped — and the previous Georgia fall-through left headings on an OS-dependent serif). Latin is unaffected in both cases.

**Since #8250 `--sans` and `--num` are served by Golos Text, ONE VARIABLE file (wght 400–900): any weight in that range, 650 included, is rendered exactly.** The rest of this paragraph describes the static fallback faces (Zen Kaku Gothic New / Antique), which still have only 400 / 500 / 700 — it applies to a character Golos Text does not carry. `--display` (Cormorant Garamond) is 500–600 only; a heavier weight on it is clamped to 600.

**The fallback faces have 400 / 500 / 700 and nothing else — `Zen Old Mincho` alone also has 600.** A weight
outside that set is not an error and not a smaller step; CSS font matching silently rounds it to a
face that does exist (for a target above 500 it searches UPWARD first, so `600` lands on `700`). So
asking for 600 on `--sans` or `--num` does not give you something between medium and bold — it gives
you bold, while reading in the stylesheet as if it were lighter. Write the weight you will actually
get. This is why #5858 found two labels at nominally different weights (600 and 700) rendering
identically, and why #5862 had to pin the Cyrillic face: a variable face that honoured 600 exactly,
inside a family whose Latin faces rounded it to 700, made the two scripts disagree in one string.

**Mobile minimum:** body ≥ 16px (prevents iOS Safari auto-zoom on focused inputs).

## Spacing (4px base)

```css
--space-1: 4px    --space-2: 8px    --space-3: 12px   --space-4: 16px
--space-5: 20px   --space-6: 24px   --space-7: 28px   --space-8: 32px
--space-10: 40px  --space-12: 48px  --space-16: 64px
```

Admin surfaces: card pad `--space-3`–`--space-4`, row gap `--space-2`.
Tenant/public: section rhythm `--space-6`–`--space-12`, card pad `--space-4`.

**The names are `--space-N`. This table said `--sp-N` until #5859, and those aliases have not existed
since #1731**, which migrated them to their call sites and deleted them. The correction matters more
than a rename usually would, because of *how* the wrong name fails: an undefined custom property
inside a shorthand invalidates the **whole declaration**, so `gap: 12px var(--sp-8)` does not fall
back to 12px — it drops the gap entirely, silently, with no console error and no failing build. A
doc that names a token which no longer exists is therefore not a cosmetic staleness; it hands the
next author a value that deletes the rule they were writing.

## Radii

```css
--r-sm: 8px     /* inputs, small buttons, badges-as-rect */
--r-md: 11px    /* cards, panels, primary buttons */
--r-lg: 14px    /* large cards, date tiles */
--r-xl: 18px    /* hero containers, full-bleed feature blocks */
--r-pill: 100px /* badges, chips, tier signal, mobile CTAs */
```

## Surface depth

```
paper-deep → sidebar, recessed wells, dividers
paper      → page background
paper-1    → cards, panels, list rows
paper-2    → inputs, highest raised element
```

Depth = warm tone steps + 1px hairline. **No drop shadows.** Every card gets 1px `--line` edge. Primary CTA may use `box-shadow` with `--take-glow` — nowhere else.

## Texture — washi grain

Every surface: inline SVG fractal noise, `::before` pseudo-element.
- Light: opacity 0.5, mix-blend multiply
- Dark: opacity 0.35, mix-blend overlay
- Mobile: raise baseFrequency to ~0.75

Brush-stroke divider: `height 1px; background: linear-gradient(90deg, transparent, --line-1 20% 80%, transparent)`
