# Layout Ergonomics

Sources: ux-foundation.md (TRC-UX-FOUNDATION-001, VERIFIED 2026-06-11), ui-system-spec.md (TRC-UI-SYSTEM-001)
Audit trail for [verify] resolutions: docs/ui/references/ux-foundation-sources.md

---

## Device matrix (input boundary values)

| Class | Reference device | Logical width | Input | Role |
|-------|-----------------|--------------|-------|------|
| Small phone | iPhone SE / mini | 375px | touch | hardest case, lower bound |
| Base phone | iPhone 14 / 15 | 390px | touch | audience median (students) |
| Large phone | 15 Pro Max / Android | 430px | touch | |
| Tablet portrait | iPad 10.9" | 820px | touch | practitioner |
| Tablet/laptop | — | 1024px | touch + pointer | sidebar-layout threshold |
| Desktop | — | 1440px | pointer | admin |

Rules:
- **Mobile-first**: 375/390 layout is designed first, adapted up. Students are the largest audience, on phones.
- Breakpoint of record: one-column + bottom-reachable primary below ~768px; sidebar + content at/above the tablet/laptop threshold.
- Touch targets ≥44px on all touch classes, including iPad.

## Touch targets

- **Minimum**: 44 × 44 CSS px (Apple HIG; confirmed independently by WCAG 2.1 SC 2.5.5 — https://www.w3.org/WAI/WCAG21/Understanding/target-size.html)
- **Primary actions**: 48 × 48 CSS px minimum
- Hit area, not glyph — visual may be smaller; padding closes the gap

Anthropometric basis: MIT TouchLab fingertip 1.6–2 cm, thumb ~2.5 cm (per NNG/WCAG). NNG minimum contact area 1 × 1 cm. The 44pt/48dp standards encode this range. Source: NNG https://www.nngroup.com/articles/touch-target-size/ and WCAG 2.1 SC 2.5.5.

Material 3 (48dp): M2 source confirmed at https://m2.material.io/design/usability/accessibility.html. M3 pages returned HTTP 404 at verification (2026-06-11) — M2 basis applies; value unchanged. [unverified from live M3 source]

## Thumb zones (Hoober 2013)

Source: Hoober, S. "How Do Users Really Hold Mobile Devices?" UX Matters, Feb 2013. https://www.uxmatters.com/mt/archives/2013/02/how-do-users-really-hold-mobile-devices.php

Key findings:
- ~49% of users hold the phone one-handed (thumb operates the screen)
- ~75% of touches made with thumb
- Reach zones shown as colour-coded diagrams — **no hard percentage figures in the primary source** (the zone areas are not quantified as %)
- Natural reach (easy) is the lower-middle of the screen; top corners are hardest

FlowOS application: primary actions in the lower portion of the phone screen (practical proxy: bottom third, reachable without grip shift). **Top corners are hardest to reach — never place a primary action top-right on mobile.** This is a desktop-navigation convention, wrong for touch.

## Fitts's Law (pointer/desktop model)

Primary source: Fitts, P. M. (1954). The information capacity of the human motor system in controlling the amplitude of movement. *Journal of Experimental Psychology*, 47(6):381–391. DOI: 10.1037/h0055392

Formula (Shannon/MacKenzie, ISO 9241): MT = a + b·log₂(D/W + 1)
- MT = movement time; D = distance to target; W = target width
- Larger targets and shorter distances reduce acquisition time

FlowOS application (desktop/pointer): pointer-frequent actions should be closer and larger. Not the model for touch — use HIG/Hoober for touch targets.

## Spacing grid

4px base: `--sp-1: 4px` through `--sp-16: 64px` (see washi-tokens.md).
8px effective grid for layout (4px = half-step for tight pairs).
Mobile side margins: 16px (`--sp-4`).

## Forms

- Max-width: ≤ 640px on desktop. Never full-width inputs or buttons on desktop.
- Full-width on mobile is correct (minus 16px margins each side).
- Label → input gap: `--sp-2` (tight grouping). Inter-field gap: `--sp-5` (separation). This proximity is the provable grouping principle.

## Breakpoints and layout rules

| Breakpoint | Behaviour |
|-----------|-----------|
| `< sm` (375–639) | Single column. Sidebar → bottom nav / drawer. Sticky CTA. Stacked meta. |
| `sm–md` (640–1023) | Single column wider; tenant cards roomier; admin sidebar may persist on tablet. |
| `≥ md` (1024+) | Two-column tenant; full admin sidebar + main + rail. |

Universal:
- `padding-bottom: max(16px, env(safe-area-inset-bottom))` on sticky bars / FlowMobileNav
- `env(safe-area-inset-*)` on all fixed/sticky headers and footers (notch, home indicator)
- Avatar/image: `width`+`height` explicit (no layout shift); lazy-load
- `prefers-reduced-motion`: no entrance animation on cards/hero; grain is static

## Typography minimums on mobile

- Body text: ≥ 16px (prevents iOS Safari auto-zoom on focused inputs < 16px). Use rem.
- Captions: ≥ 12px.

## iOS behavioural conventions (adopted, not the visual style)

FlowOS primary users are on iPhone/iPad. Adopt Apple HIG *metrics and behaviours* — not SF Pro, iOS blue tints, or system symbols.

- **Native pickers on mobile**: `<input type="date">` / `<input type="time">` render iOS native wheels. Use on phones instead of custom JS calendars.
- **Sheets over dialogs**: phone modal flows = bottom sheets (slide-up, drag-dismiss). Centered dialogs only on ≥ tablet.
- **Back navigation**: every drill-in has an explicit back control top-left; never rely on browser chrome alone.
- **No hover-only affordances**: anything revealed on hover must have a touch-visible equivalent (visible icon, long-press, or `⋯` menu).
- **Tap feedback within 100ms**: active state tint; 60fps scroll (no heavy shadows/blurs on scrolling content).

What we do NOT copy from iOS: SF Pro font, iOS blue tints, translucency/frosted blurs, SF Symbols, skeuomorphic controls. Visual character stays washi.
