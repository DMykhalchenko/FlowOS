# Landing Page — Modernization & Fix Brief

Trace ID: TRC-LANDING-FIX-001
Related: landing-page-blueprint.md, design-concept.md, design-philosophy.md,
ui-system-spec.md, loading-and-progress-spec.md, ui-forms-and-nav-fix-brief.md
Reference mockup: brand-assets/washi-landing-wave-hero.html
Source: build review screenshots 2026-06-09 (hero + values + process + final CTA)
Status: Actionable prompt for Claude Code.

---

## Goal

The current landing works structurally and the copy is strong, but it reads as
a "Bootstrap theme": bordered cards, centered symmetry, flat single tone, even
dead vertical space. Modernize it **the washi way** — NOT by adding gradients,
drop-shadows, or glass (those violate design-philosophy: depth via tone + hairline,
honest materials). Modern here means: remove borders, introduce tonal zones,
asymmetry, density rhythm, and the wave motif as a connective element.

Read first: design-philosophy.md (depth principle, stillness + transient-motion
exception), design-concept.md (washi tokens), ui-system-spec.md (components),
loading-and-progress-spec.md (motion is transient-only), and the reference mockup
brand-assets/washi-landing-wave-hero.html (wave hero direction).

---

## Why it currently reads as "Bootstrap" (fix these signals)

1. **Bordered cards.** Content wrapped in outlined rounded rectangles (values 2×2,
   final CTA). Visible borders = the #1 template signal. Modern washi separates
   with **space and tone**, not contours.
2. **Centered symmetry everywhere.** Section titles, CTA, grid all centered. Reads
   as default template. Introduce left-alignment and intentional asymmetry.
3. **Even vertical air.** Identical large gaps everywhere = "empty form", not
   breathing. Use **density contrast** — some areas tight, some open, with rhythm.
4. **Flat single tone.** Whole page on one --paper. No zone changes. Introduce
   alternating tonal bands to create chapters and rhythm.
5. **Pill buttons / mid radius.** Recognizable bootstrap radius. Tighten per the
   button system (forms-fix-brief).

---

## Fixes (priority order)

### P0 — Hero (the weakest screen)
- Replace the **logo-in-a-box** right card with the **wave line-motif visual**
  (see washi-landing-wave-hero.html): washi line-wave (water --wave + --take),
  diagonal, NOT Hokusai's image. It fills the dead right zone with meaning.
- Add the **background diagonal wave lines** behind the hero (very faint, like a
  watermark) to kill the empty symmetry.
- **Transient motion (sanctioned):** wave lines draw-on ONCE at page load
  (~2.2–2.6s, stroke-dashoffset), then rest. Sun/spray fade in once. MUST respect
  `prefers-reduced-motion` (static, drawn, no animation). No looping, ever.
- Remove kanji decoration: drop 和 from the eyebrow and 忍·和紙 from the (removed)
  logo card. Kanji only in the logo.
- Eyebrow: "PRACTITIONER-FIRST PLATFORM" (drop "STUDIO", teacher-first).

### P0 — De-card the page (biggest modernization lever)
- **Values 2×2**: remove the borders. Separate the four items with space + a
  single hairline divider (or subtle tone block --paper-1 with NO border). They
  should read as content regions, not `.card` components.
- **Final CTA**: remove its bordered box entirely. Make it an **accent band** —
  a full-width tonal zone (either filled --take with inverted text, or --paper-deep)
  — so the closing call stands out instead of being one more pale card.
- Contrast: card/region body text to --sumi-2 (current pale grey fails AA on the
  pale panel — same issue flagged in handoff-addendum #1).

### P1 — Tonal zones & rhythm
- Alternate section backgrounds to create chapters: e.g. hero --paper → values
  --paper-1 → process --paper → final-CTA accent band. Subtle steps, not high
  contrast — washi tone-stepping.
- **Compress vertical space** ~30–40% between sections; replace uniform gaps with
  rhythm (tighter within a section, open between chapters).
- Left-align section headings (eyebrow + Mincho H1) rather than centering; let the
  content sit asymmetrically with intentional whitespace on one side.

### P1 — Process steps as a flow
- The 3-step "Create / Invite / the rest runs itself" section: connect the steps
  with the **wave line motif** running left→right through them (a thin flow line),
  or numbered with a hairline connector. Currently they float unconnected. This
  ties back to the hero wave — one visual language.

### P2 — Polish
- Buttons: tighten to the button system (forms-fix-brief) — consistent radius,
  primary/ghost, sized to content.
- Header/footer logo seal is the OLD green square — replace when the gyōsho 忍
  vector lands (logo-gyosho-brief.md). Placeholder for now.
- Grain uniform across nav and body (no heavier strip on the top bar).
- Footer is fine; keep "© 2026 FlowOS · Practitioner-first by design".

---

## What modern means here (guardrails)

Do: remove borders, tonal zones, asymmetry, density rhythm, generous-but-purposeful
whitespace, the wave motif, strong type hierarchy (Mincho display + clean sans body).

Do NOT: gradients, drop-shadows, glassmorphism, glows, neon, looping animation,
parallax, multiple accent colors. Depth stays tone-steps + hairlines (design-
philosophy §3). Calm and earthy is the brand — modern within that, not trendy
against it.

Reference for the target feel: the restraint of Linear/Vercel/Stripe landings
(no borders, tonal zones, type hierarchy, asymmetry) — but rendered in warm washi
paper + sumi + bamboo, not cool tech-minimal. Borrow the *structure discipline*,
keep the washi soul.

---

## Acceptance criteria
- No visible bordered cards on the landing (values + final CTA de-carded).
- Hero has the wave visual (not logo-box) + faint background wave; transient
  draw-on once, reduced-motion respected, no loop.
- At least 3 distinct tonal zones creating section rhythm.
- Section headings left-aligned / asymmetric, not all centered.
- Vertical spacing compressed and rhythmic, not uniform dead air.
- Process steps visually connected (wave/flow line).
- Body text passes AA on its background, both themes.
- No kanji outside the logo; eyebrow drops "STUDIO".
- Screenshots at 1440 + 390px, both themes, in the PR (per frontend-ux skill).
