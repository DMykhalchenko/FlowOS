# Loading & Progress UX Spec (Washi)

Trace ID: TRC-UI-LOADING-001
Related: TRC-UI-SYSTEM-001, TRC-DESIGN-PHILOSOPHY-001, TRC-DESIGN-CONCEPT-001
Status: Active

---

## Purpose

Define loading screens, spinners, skeletons, and progress feedback in the washi
system. This is the **one sanctioned home for motion** (design-philosophy
principle 4): loading is transient, not a lived-with surface, so tasteful
movement is allowed here where it is forbidden on persistent elements.

Everything here must respect `prefers-reduced-motion` (see §6).

---

## 1. Principles

- **Motion is allowed because it is transient.** A spinner exists only while
  waiting; it is not a persistent brand element. This is the exception that
  proves the static-by-default rule.
- **Calm, not anxious.** Loading should feel like ink settling on paper, not a
  frantic spinner. Slow, smooth, low-contrast.
- **Honest progress.** Use determinate progress when the duration is known;
  indeterminate only when it genuinely is not.
- **Layout stability.** Skeletons reserve the exact final dimensions so content
  does not shift when it arrives (design-policy.md visual stability).
- **Tiered by wait length** (§2) — don't show a full screen for a 200ms fetch.

---

## 2. Which feedback for which wait

| Wait | Feedback |
|------|----------|
| < 150ms | Nothing. Don't flash anything. |
| 150ms–1s | Inline spinner or subtle skeleton on the affected region only. |
| 1s–10s | Skeleton for content regions; spinner for actions; progress bar if measurable. |
| > 10s or app boot | Full loading screen (§3) with the seal + calm message. |
| Background/optimistic | No blocker; inline status, toast on completion. |

Avoid spinner flON/flash: if a request usually resolves < 150ms, delay showing
any spinner by ~150ms so fast responses never flash one.

---

## 3. App loading screen (boot / splash)

Shown on initial app load or a genuine > ~1s full-page transition.

Composition:
- Centered on the washi `--paper` background, with the paper-grain texture.
- **The static 忍 seal** at splash size (64px), centered.
- Below it, a **single calm progress indicator** — the "ink" bar (§4.2) or a
  quiet spinner (§4.1). One indicator, not several.
- Optional one-line message in Mincho serif, `--sumi-3`, e.g. a neutral
  "Завантаження…" (localized). No marketing copy, no tips carousel.
- No animation on the seal itself — the seal is static; only the progress
  indicator moves. (The brand mark never animates, even here.)

Dark theme: same, on sumi `--paper` (#181712), seal and indicator in `--take`.

Do NOT:
- Animate the logo (no spin, pulse, draw-on). It stays still; the indicator carries the motion. `FlowWaiterMascot` is the one exception, for a short action without a skeleton, and never on this screen (DEC-452).
- Use element/discipline colours here — boot is brand context, bamboo-green only.
- Show multiple spinners or a busy multi-element animation.

---

## 4. Spinner & progress components

### 4.1 Spinner (indeterminate) — "ensō arc"
A single thin arc rotating slowly, evoking a brush stroke / ensō, not a generic
material ring.

- Shape: an open circular arc (~270°), round caps, like one calm brush sweep.
- Stroke: `--take` (bamboo green) on transparent; track is either none or a very
  faint `--line` ring.
- Sizes: sm 16px (inline, in buttons), md 24px (region), lg 40px (page/section).
- Stroke width: 2px (sm), 2.5px (md), 3px (lg).
- Rotation: smooth linear, **slow — ~1.1s per revolution** (calm, not anxious).
  Easing linear for rotation; the arc length stays constant (no
  dash-grow "breathing" — that reads as nervous).
- In a primary `--take` button, the spinner is `--ink-on-take` (the on-green text
  colour) so it's visible on the green fill.

### 4.2 Determinate progress — "ink bar"
For known-duration or measurable operations (uploads, multi-step).

- Track: `--paper-deep` (or `--line` on raised surfaces), height 4px, radius pill.
- Fill: `--take`, grows left→right, width = percent. Smooth width transition
  (200–300ms ease) on value change.
- Optional numeric percent in `--num` font, `--sumi-3`, trailing.
- No stripes, no shimmer on the fill — calm solid ink.

### 4.3 Indeterminate bar
When a bar is wanted but progress is unmeasurable: a short `--take` segment
sweeps left→right across the `--paper-deep` track, ~1.4s per pass, ease-in-out.
Prefer the ensō spinner (§4.1) over this for most cases.

---

## 5. Skeletons

For content regions during 1s–10s loads (lists, cards, profile, calendar).

- Shape: replicate the final layout's blocks (avatar circle, text lines, card
  rectangles) at the exact final dimensions — no layout shift on resolve.
- Fill: `--paper-1` block on `--paper`; or `--paper-2` on raised surfaces.
- Motion: a **slow, low-contrast shimmer** — a faint lighter band drifting across
  at ~1.6s, very subtle (opacity delta small). On `prefers-reduced-motion`, no
  shimmer — static blocks only.
- Text-line skeletons: rounded bars at line height, varied widths (e.g. 100%,
  85%, 60%) so it reads as text, last line shorter.
- Never shimmer the brand seal or icons — skeletons are for content only.
- Replace skeleton with real content as soon as data arrives; don't hold a
  minimum skeleton time (that's dishonest waiting).

### Per-archetype skeleton notes
- **Tenant-mobile profile**: avatar circle + name bar + 2 discipline bars +
  3 class-card skeletons. Sticky CTA area can show a disabled (not skeleton) state.
- **Admin lists / FlowDataGrid**: header row solid, 6–8 skeleton rows, trailing
  value column narrower.
- **Calendar**: keep the day/week grid lines, skeleton the slot blocks.

---

## 6. Reduced motion & accessibility

- `prefers-reduced-motion: reduce`:
  - Spinner: replace rotation with a static arc + an accessible "loading" label,
    or a simple opacity fade between states. No continuous spin.
  - Skeleton: no shimmer; static blocks.
  - Progress bar: width changes still allowed (they convey real information), but
    no decorative sweep.
- All loading states need an accessible name: `role="status"` +
  `aria-live="polite"`, with a localized "Loading…" / "Завантаження…" text
  (visually hidden if the design shows only a spinner).
- Spinners/bars must meet contrast ≥ 3:1 against their background (`--take` on
  paper passes; verify in both themes).
- Never communicate loading by colour alone — the motion or a label carries it.
- Determinate progress announces meaningful milestones to screen readers
  (e.g. step changes), not every percent tick.

---

## 7. Implementation notes

- Build as `Flow*` primitives: `FlowSpinner` (size, variant), `FlowProgressBar`
  (value | indeterminate), `FlowSkeleton` (shape: text | block | circle, +
  count), and a `FlowLoadingScreen` (boot/full-page).
- Animate `transform` (rotation) and `opacity` only — never layout properties
  (design-policy.md performance rule). Target ≤ 16ms/frame on mid-range mobile.
- The ensō arc: an SVG `<circle>` with `stroke-dasharray` set to ~75% circumference
  and a CSS `rotate` animation on the element; do NOT animate the dash (keep arc
  length constant). Or a conic-gradient mask — either is fine; transform-only.
- Spinner delay: wrap in a 150ms show-delay so fast loads don't flash it.
- No `localStorage`/timers that hold artificial minimum durations.

---

## 8. What to avoid

- Spinning, pulsing, or drawing-on the 忍 seal. The mark is static everywhere.
- Multiple simultaneous spinners on one screen.
- Fast/anxious spin speeds; bouncing dots; shimmer that's too bright.
- Element/discipline colours in loading (loading is brand context → bamboo green).
- Full loading screen for sub-second waits.
- Skeleton that doesn't match final layout (causes shift).

---

## References
- `docs/ui/archetypes.md` — components, tokens, archetypes
- `docs/product/design-concept.md` — washi palette, grain
- `docs/product/design-philosophy.md` — principle 4 (stillness; transient-motion exception)
- `docs/ui/design-policy.md` — motion performance rules, visual stability, a11y
- `docs/ui/accessibility-responsive.md` — reduced-motion, contrast baseline
