# Design System

Trace IDs: FLOWOS-UI-M0-FOUNDATION, FLOWOS-BRANDING-THEMING
Related: #163, #164

## Direction

Two distinct UI contexts with different priorities:

| Context | Goal | Approach |
|---|---|---|
| **Public website / landing** | Custom branded, memorable, SEO-ready | Fully custom Blazor components + FlowOS design tokens |
| **Admin / client area** | Efficient, dense, consistent | Radzen Blazor components styled with FlowOS design tokens |

Radzen is the baseline component library for admin and client area. It is **not** used on the public website or landing pages.

---

## Design Tokens

All visual values are expressed as CSS custom properties. Components never use hardcoded colours, font sizes, or spacing values.

### Colour tokens

```css
/* Surface */
--color-surface-page
--color-surface-raised       /* cards, panels */
--color-surface-overlay      /* tooltips, popovers */
--color-surface-sidebar

/* Text */
--color-text-primary
--color-text-secondary
--color-text-disabled
--color-text-inverse          /* on dark/action backgrounds */
--color-text-link

/* Borders */
--color-border-default
--color-border-focus          /* keyboard focus ring */
--color-border-error

/* Action (buttons, interactive elements) */
--color-action-primary        /* resolves to --color-tenant-primary */
--color-action-primary-hover
--color-action-primary-active
--color-action-primary-disabled
--color-action-secondary
--color-action-destructive

/* Tenant injection points */
--color-tenant-primary        /* set at tenant layout root */
--color-tenant-accent         /* optional */

/* Feedback */
--color-feedback-success
--color-feedback-warning
--color-feedback-error
--color-feedback-info
```

Light and dark sets are defined under `[data-theme="light"]` and `[data-theme="dark"]` selectors.

### Typography

One shared font stack for all contexts:

```css
--font-family-base: "Inter", system-ui, -apple-system, sans-serif;
--font-family-mono: "JetBrains Mono", "Fira Code", monospace;
```

Scale:

| Token | Size | Weight | Line height | Use |
|---|---|---|---|---|
| `--text-xs` | 11px | 400 | 1.4 | Labels, badges, captions |
| `--text-sm` | 13px | 400 | 1.5 | Secondary body, table cells |
| `--text-base` | 15px | 400 | 1.6 | Primary body copy |
| `--text-md` | 17px | 500 | 1.5 | Emphasis, card titles |
| `--text-lg` | 20px | 600 | 1.4 | Section headings (admin) |
| `--text-xl` | 26px | 700 | 1.3 | Page headings |
| `--text-2xl` | 34px | 700 | 1.2 | Hero / landing headings |
| `--text-3xl` | 48px | 800 | 1.1 | Landing hero (large) |

### Spacing

Base unit: 4px.

```css
--space-1:  4px
--space-2:  8px
--space-3:  12px
--space-4:  16px
--space-5:  20px
--space-6:  24px
--space-8:  32px
--space-10: 40px
--space-12: 48px
--space-16: 64px
```

### Elevation

```css
--shadow-sm:   0 1px 2px rgba(0,0,0,.06)
--shadow-md:   0 4px 12px rgba(0,0,0,.08)
--shadow-lg:   0 8px 24px rgba(0,0,0,.12)
--shadow-xl:   0 16px 48px rgba(0,0,0,.16)
```

Dark theme overrides shadow opacity to preserve perception at lower contrast.

---

## Core Components

### Public website / landing

Custom-built Blazor components. No third-party UI library.

Required primitives:
- `<HeroSection>` — full-viewport branded hero with motion
- `<SectionBlock>` — scroll-triggered reveal section
- `<PublicButton>` — primary/secondary/ghost variants
- `<FeatureCard>` — icon + headline + body card
- `<ClassCard>` — schedule/class preview card
- `<InstructorCard>` — instructor profile card
- `<PublicBookingCta>` — sticky booking call-to-action
- `<PublicNav>` — sticky transparent-to-filled navigation
- `<Footer>` — tenant-branded footer

### Admin / client area (Radzen-based)

Base components from Radzen Blazor, wrapped with FlowOS design tokens:

| Radzen component | FlowOS wrapper | Notes |
|---|---|---|
| `RadzenDataGrid` | `<FlowDataGrid>` | Token overrides applied via CSS variables |
| `RadzenTextBox` / `RadzenPassword` | `<FlowInput>` | Unified form control styling |
| `RadzenDatePicker` | `<FlowDatePicker>` | |
| `RadzenDropDown` | `<FlowSelect>` | Prefer this over native `<select>` |
| `RadzenButton` | `<FlowButton>` | Applies action token colours |
| `RadzenTabs` | `<FlowTabs>` | |
| `RadzenCard` | `<FlowCard>` | |
| `RadzenSidebar` | used directly | Styled via CSS tokens |
| `RadzenNotification` | `<FlowToast>` | Wraps Radzen notification service |

Radzen components are wrapped so token overrides are centralised. Business logic must not live inside wrapper components.

---

## Radzen Usage Boundaries

**Radzen IS used for:**
- Admin area data grids, forms, date pickers, dropdowns, tabs
- Client area forms and interactive elements
- Internal charts/statistics in admin dashboard

**Radzen IS NOT used for:**
- Public website or landing pages
- Any component where the FlowOS brand requires unique motion or shape
- Custom public booking flow if it has a distinct visual identity requirement

**Override rules:**
- Override Radzen styles only through CSS custom property injection — never by patching Radzen source.
- Radzen theming variables map to FlowOS design tokens in a single `radzen-theme.css` override file.
- Do not use Radzen's built-in theme presets — FlowOS tokens are the single source of truth.
- If a Radzen component cannot be styled adequately through token overrides, replace it with a custom component. Document the replacement in a code comment.

---

## Landing-Page Motion Principles

Motion on the public landing page must serve brand perception, not distract from content.

**Rules:**
- Scroll-triggered reveals: sections and feature cards animate in as they enter the viewport (opacity + slight translate-Y). Duration: 400–600 ms, easing: `cubic-bezier(0.16, 1, 0.3, 1)`.
- Hero entrance: staggered reveal of headline → subhead → CTA. Total duration ≤ 1.2 s.
- Parallax: apply only to background/decorative layers, never to primary content or CTAs.
- No looping or auto-playing motion that competes with reading.
- All motion must respect `prefers-reduced-motion`: when set, replace transitions with instant visibility changes (`opacity: 1` without animation).
- Never block interactivity while animations run — use `pointer-events: none` only on decorative overlays during entrance, remove immediately.

**Performance constraints:**
- Animate `opacity` and `transform` only — never `width`, `height`, `top`, `left`, or `box-shadow` (forces layout/paint).
- Target ≤ 16 ms per frame on mid-range mobile.
- Test on a throttled CPU profile before shipping any new animation.

---

## Accessibility and Contrast Rules

All UI surfaces must meet WCAG 2.1 AA as a minimum:

| Requirement | Rule |
|---|---|
| Normal text contrast | ≥ 4.5:1 against background |
| Large text contrast (≥ 18px bold / ≥ 24px regular) | ≥ 3:1 against background |
| Interactive element contrast | ≥ 3:1 against adjacent background |
| Keyboard focus ring | Visible, ≥ 3:1 contrast, never `outline: none` without a visible replacement |
| Tenant primary colour | Must pass 4.5:1 against white (`--color-surface-page` light) and near-black (dark) before activation |

Additional rules:
- All images must have descriptive `alt` text. Decorative images use `alt=""`.
- All form controls must have an associated `<label>` or `aria-label`.
- No colour alone conveys state — pair with icon, pattern, or text label.
- Interactive elements have clear hover and focus states distinct from default.
- Reduced-motion fallback required for all scroll-triggered and entrance animations.

---

## References

- `docs/product/branding.md` — brand direction, tenant branding model, light/dark token strategy
- `docs/product/ux-ia.md` — page inventory, UX principles, landing motion guidelines
- `docs/patterns/blazor-patterns.md` — Blazor component composition and styling patterns
- `docs/architecture/stack.md` — Radzen listed under UI component library
