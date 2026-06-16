# FlowOS — UI System Spec (Washi)

Trace ID: TRC-UI-SYSTEM-001
Related: TRC-DESIGN-CONCEPT-001, TRC-UI-BLUEPRINT-001 (component-catalog), #320, #324
Status: Active concept — source of truth for UI tasks

---

## Purpose

This is the applied build system for FlowOS UI. `design-concept.md` defines the
*why* and the palette; this document defines the *how* — the concrete blocks
every page is assembled from, so each future task references a system instead of
inventing one.

It composes with two existing docs:
- `component-catalog.md` — component family names (`FlowButton`, `ClassCard`, …)
  are kept; this spec gives them washi values and states.
- `design-system.md` — superseded on palette/typography by the washi tokens in
  `design-concept.md`. Token *names* may be reused; token *values* come from washi.

---

## 1. Foundations

### 1.1 Spacing — 4px base

```
--sp-1: 4px    --sp-2: 8px    --sp-3: 12px   --sp-4: 16px
--sp-5: 20px   --sp-6: 24px   --sp-8: 32px   --sp-10: 40px
--sp-12: 48px  --sp-16: 64px
```

Density rules:
- Admin / operational surfaces: card padding `--sp-3` to `--sp-4`, row gap `--sp-2`.
- Tenant / public surfaces: section rhythm `--sp-6` to `--sp-12`, card padding `--sp-4`.
- Never mix densities within one surface.

### 1.2 Radii

```
--r-sm: 8px     /* inputs, small buttons, badges-as-rect */
--r-md: 11px    /* cards, panels, primary buttons */
--r-lg: 14px    /* large cards, date tiles, phone-frame inner */
--r-xl: 18px    /* hero containers, full-bleed feature blocks */
--r-pill: 100px /* badges, chips, tier signal, mobile CTAs */
```

Seal (logo) radius scales with size: 4px @16px → 14px @64px.

### 1.3 Type scale

Fonts (from design-concept):
```
--sans:  'Zen Kaku Gothic New'        /* UI, body, labels */
--serif: 'Zen Old Mincho'             /* names, headings, brand, section labels */
--num:   'Zen Kaku Gothic Antique'    /* numbers, metrics, times, Довіра */
```

| Role | Size | Weight | Tracking | Font |
|------|------|--------|----------|------|
| Display | 26–32px | 700 | -0.02em | num |
| H1 (name / page title) | clamp(24,3vw,30)px | 600 | -0.01em | serif |
| H2 (card title) | 15px | 500 | 0 | sans |
| Body | 14px | 400 | -0.01em | sans |
| Body-sm (meta) | 12–13px | 400 | 0 | sans |
| Label (eyebrow) | 11px | 600 | 0.10em uppercase | serif |
| Mono-num (inline) | 13px | 500 | 0.02em | num |

Rules:
- Never scale font-size with viewport except H1 `clamp`.
- Metric value dominates its label by ~3x visual weight.
- Numbers always `--num`. Times, dates, points, Довіра, counts.
- Section labels use serif + uppercase + the brush tick (see §3.6).

### 1.4 Surface levels

Depth = warm tone steps + 1px hairline. **No drop shadows for depth.**

```
paper-deep  → sidebar, recessed wells, dividers
paper       → page background
paper-1     → cards, panels, list rows
paper-2     → inputs, highest raised element
```

Each level visibly distinct when adjacent. Every card carries a 1px `--line`
edge. Glow (`box-shadow` with `--take-glow`) is allowed ONLY on the primary CTA.

---

## 2. Icon system

### 2.1 Style

- **Geometric line icons.** Stroke-based, not filled (except tiny status dots).
- `viewBox="0 0 18 18"` or `0 0 20 20` baseline grid.
- `stroke-width: 1.5` at 18–20px; `1.4` at ≤16px.
- `stroke-linecap: round`, `stroke-linejoin: round`.
- `stroke: currentColor` — icon inherits text colour by context.
- One accent fill element permitted per icon (a dot, a check) in `--take` or
  `--ouchre` to echo the duotone painting style.

### 2.2 Sizes by context

| Context | Size | Stroke |
|---------|------|--------|
| Inline with text | 12–14px | 1.4 |
| Nav item (sidebar / bottom) | 17–20px | 1.5 |
| Card / summary icon | 18–24px | 1.5 |
| Empty-state / feature | 32–40px | 1.5 |

### 2.3 Required set (by module)

Group icons by the module they serve. One consistent line style across all.

```
Core / shell:   dashboard, schedule, bookings, clients, settings, search,
                menu, share, close, chevron, back-arrow, plus
Trust:          tier-seal (忍 motif), trust-dot, milestone-step
Practitioner:   profile, discipline-tag, location-pin, instructor
Booking:        calendar, clock, spots, check-confirmed, waitlist
Scheduling:     class, recurring, room, duration
Membership:     membership-card, visits, renew, expiry
Payments:       payment, receipt, refund, exception
Gamification:   trophy/star, streak-flame, reward-gift, leaderboard
Shop:           product, order, cart
Content Hub:    page-doc, publish, draft, seo, editor-bold/italic/h1/h2/link/image
Notifications:  bell, success-check, warning-triangle, info
```

### 2.4 Rules

- Icon + label for any functional action. Never icon-alone for actions.
- Decorative icons may stand alone only in hero/empty states.
- Status communicated by colour **and** icon/text, never colour alone.
- Streak flame uses `--ouchre`, not orange-red.

---

## 3. Component catalog (washi values + states)

Component *names* from `component-catalog.md`. Values here.

### 3.1 FlowButton

| Variant | Background | Text | Border | Extra |
|---------|-----------|------|--------|-------|
| primary | `--take` | `--ink-on-take` | none | `box-shadow: 0 4px 16px --take-glow` |
| secondary | transparent | `--sumi-2` | 1px `--line-1` | hover: text `--sumi`, border `--border-2`-equiv |
| ghost | transparent | `--sumi-2` | none | hover bg `--paper-1` |
| destructive | transparent | `#a8472f`(light)/`#c25a40`(dark) | 1px same | confirm required |
| disabled | `--paper-deep` | `--sumi-3` | none | no glow, no pointer |

Sizes: sm (height 32, pad 0 14, text 13) · md (height 40, pad 0 20, text 14) ·
lg (height 48–52, pad 0 28, text 15–16, used for mobile CTA).
Radius `--r-md`. Primary is NEVER neon and NEVER a full-bleed slab — mobile CTA
is full-width but height-bounded with glow.

### 3.2 Badges

| Type | Background | Text | Border | Dot |
|------|-----------|------|--------|-----|
| status: published/active | `--take-lo` | `--take` | — | — |
| status: draft/neutral | `--paper-2` | `--sumi-3` | 1px `--line` | — |
| status: scheduled/pending | `--ouchre-lo` | `--ouchre` | — | — |
| tier-trust | `--take-lo` | `--take` | 1px `--take` | `--take` dot |
| streak | transparent | `--ouchre` | — | flame glyph |
| delta (+240) | `--take-lo` | `--take` | — | num font |

tier-trust badge — **deprecated** (RES-007: Щаблі removed; DEC-035: trust is
self-only and never a public/discovery signal). There is **no public trust badge**:
Довіра balance is visible to the owner only (`/practitioner/trust`, tier-free
summary — trust-economy §7 Privacy Model, "numeric balance: visible to others = No").
The row is retained only until call sites are removed; do not use for new surfaces.

### 3.3 Cards

**ClassCard** (booking): date-tile (`--r-lg`, paper-2) + info column + action
column. Padding `--sp-4`, gap `--sp-3`, radius `--r-lg`, 1px `--line`. Full
state: `opacity .5`, disabled book button.

**FlowMetricCard**: label (serif uppercase, sumi-3) + value (num, Display) + sub
(sumi-3). Padding `--sp-4`–`--sp-5`, radius `--r-md`. `.accent` variant: `--take-lo`
bg, `--take` border, `--take` value.

**FlowSummaryCard / list-row**: rank/icon + info + trailing value. Hover bg
`--paper-1`. Radius `--r-sm`–`--r-md`.

**FlowMembershipCard**: progress bar (`--take` fill on `--paper-deep` track),
visits in num font, renew link in `--take`.

### 3.4 Forms (FlowInput / FlowSelect)

- Background `--paper-2` (highest surface = looks "inset" on warm paper).
- Border 1px `--line-1`, focus border `--take`.
- Radius `--r-sm`. Text `--sumi`, placeholder `--sumi-4`.
- Label: Body-sm, `--sumi-2`. Field error: destructive colour + icon + text.

### 3.5 Navigation

**Sidebar (admin, desktop/tablet)**: `--paper-deep` bg, 1px `--line` right edge.
Nav item: 8–9px pad, radius `--r-sm`, text `--sumi-2`. Active: `--take-lo` bg,
`--take` text, 2px left border `--take`, weight 500.

**FlowMobileNav (bottom, tenant mobile)**: sticky bottom, `--paper` with top
hairline, 3–5 items max, icon + 10px label. Active item `--take`. Respect
`env(safe-area-inset-bottom)`.

**FlowTabs / FlowSegmentedControl**: active tab `--paper-1` bg + `--sumi` text;
inactive `--sumi-3`. Prefer segmented control over dropdown.

### 3.6 Decorative system elements

- **Brush divider**: `height 1px; background: linear-gradient(90deg, transparent,
  --line-1 20%, --line-1 80%, transparent)`.
- **Section label tick**: `::before` 13–14px × 2px bar in `--take` before the
  serif uppercase label.
- **Hero sun-disc**: radial `--take-lo` glow behind avatars (woodblock motif).
- **Washi grain**: SVG fractal-noise overlay on every surface (see design-concept
  §Texture). Light multiply 0.5, dark overlay 0.35, mobile baseFrequency ~0.75.
- **Logo seal**: 忍 in Mincho on `--take` rounded square, inner carved edge.

---

## 4. Page archetypes

Pages are instances of one of these. A task says "build X as archetype Y".

### 4.1 Tenant-Mobile (student-first)

Primary for: practitioner public page, booking flow, client area.
Designed from 375px up; desktop is enhancement.

```
[notch-aware top bar: brand seal + share]   (~42px top pad)
[hero: avatar, name(serif), disciplines, tier badge]
[brush divider]
[section: vertical card list]
[spacer]
[STICKY bottom CTA — full-width, height-bounded, glow, safe-area]
( + FlowMobileNav if logged-in client area )
```

Rules: touch targets ≥44px hit area, sticky primary action, vertical stacking,
horizontal scroll only for peripheral lists, grain baseFrequency 0.75.

### 4.2 Tenant-Desktop

Primary for: practitioner public page (web), booking (web).
Two-column where useful (profile sticky left + content right). Same tokens,
relaxed spacing (`--sp-8`+). CTA returns to bounded width, not full-bleed.

### 4.3 Admin (practitioner / studio)

Primary for: gamification, content hub, schedule, clients, payments.
Designed from tablet/desktop; must not break on mobile (sidebar collapses to
drawer or bottom-nav < md).

```
[sidebar: paper-deep, brand seal, nav, workspace footer]
[main:
   [topbar: page title(serif) + tabs/segmented + primary action]
   [content: board/list (flex 1) + optional right rail (metrics/actions)]
]
```

Rules: dense spacing, FlowDataGrid for lists, right rail for metrics + grant/action
panels, no modals as primary workflow (dedicated pages/panels instead).

### 4.4 Public-Marketing (platform landing)

FlowOS's own landing. Dark-first washi (sumi night), Mincho hero headlines,
generous rhythm, build-in-public honesty section. Separate from tenant surfaces.

---

## 5. Responsive rules

| Breakpoint | Behaviour |
|------------|-----------|
| `< sm` (375–639) | Single column. Sidebar → bottom nav / drawer. Sticky CTA. Stacked meta. |
| `sm–md` (640–1023) | Single column wider; tenant cards roomier; admin sidebar may persist on tablet. |
| `≥ md` (1024+) | Two-column tenant; full admin sidebar + main + rail. |

Universal:
- Touch target ≥ 44px hit area (visual ≥ 38px + padding).
- `padding-bottom: max(16px, env(safe-area-inset-bottom))` on sticky bars.
- Avatar/image lazy-load with explicit dimensions (no layout shift).
- `prefers-reduced-motion`: no entrance animation on cards/hero; grain is static.
- Tenant primary may override `--take`; must pass WCAG AA on paper (light) and
  sumi (dark); `--ouchre` never overridden.

---

## 6. Theme switching

```
[data-theme="light"]  → washi light token set
[data-theme="dark"]   → sumi dark token set
```

Both sets defined in design-concept §Palette. Default follows
`prefers-color-scheme`; user override persists. Text in dark is warm paper-tone,
never pure white. Seal 忍 keeps `--ink-on-take` text on `--take` in both themes.

---

## 7. How tasks reference this

A UI task should state: target page, archetype (§4), and any components (§3) it
needs that don't yet exist. Example:

> "Build Practitioner Public Page as **Tenant-Mobile archetype** (§4.1). Reuse
> ClassCard, tier-trust badge, sticky FlowButton primary. New: discipline-tag
> chip. Both themes."

The implementer reads this spec + the relevant `brand-assets/` mockup. The mockup
shows intent; this spec defines the rules; the page spec (e.g.
`practitioner-public-page-spec.md`) defines the behaviour and states.

---

## References

- `docs/product/design-concept.md` — palette, typography, logo, texture (washi)
- `docs/ui/component-catalog.md` — component family names and state contract
- `docs/ui/brand-assets/` — washi reference mockups (mobile, profile, admin, seal)
- `docs/ui/practitioner-public-page-spec.md` — first page spec using this system
- `docs/product/trust-economy.md` — tier/Довіра signal rules (§7 privacy)
