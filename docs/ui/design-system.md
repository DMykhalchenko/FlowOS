# Design System

> **SUPERSEDED for token values** by [`design-tokens.md`](design-tokens.md) (TRC-DESIGN-SYSTEM-001). The Radzen-vs-custom strategy section below is still valid context; all token names and values now live in `design-tokens.md`. When they conflict, `design-tokens.md` wins (and its source of truth is `src/Web/FlowOS.Web/wwwroot/css/radzen-theme.css`).

Trace IDs: FLOWOS-UI-M0-FOUNDATION, FLOWOS-BRANDING-THEMING, TRC-DESIGN-SYSTEM-001
Related: #163, #164, #324

## Direction

Two distinct UI contexts with different priorities:

| Context | Goal | Approach |
|---|---|---|
| **Public website / landing** | Custom branded, memorable, SEO-ready | Fully custom Blazor components + FlowOS design tokens |
| **Admin / client area** | Efficient, dense, consistent | Radzen Blazor components styled with FlowOS design tokens |

Radzen is the baseline component library for admin and client area. It is **not** used on the public website or landing pages.

Design decisions must follow:
- `docs/product/personas-and-workflow-journeys.md` for user intent and workflow priority
- `docs/product/information-architecture.md` for route groups and navigation visibility
- `docs/product/branding.md` for platform vs tenant brand boundaries

---

## Design Tokens

All visual values are expressed as CSS custom properties. Components never use hardcoded colours, font sizes, or spacing values.

### Palette intent

FlowOS uses a restrained, calm, professional palette with tenant-controlled accents. The platform palette must not become one-note or dominated by one hue family.

| Token family | Intent |
|---|---|
| Surface | Provide quiet structure for dense operational work without heavy decoration. |
| Text | Preserve readability across public, client, admin, and notification surfaces. |
| Border | Separate controls and data regions without visual noise. |
| Action | Make primary commands visible and consistent; resolves to tenant primary colour on tenant-facing surfaces. |
| Feedback | Communicate state clearly with colour plus icon/text, never colour alone. |
| Tenant | Inject tenant identity while keeping accessibility and component structure under FlowOS control. |

Tenant colours:
- `--color-tenant-primary` is the only required tenant colour.
- `--color-tenant-accent` is optional.
- Tenant colours must pass accessibility checks before activation.
- Tenant colours must not redefine semantic feedback states such as error or warning.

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

Typography rules:
- Do not scale font size directly with viewport width.
- Use compact headings inside admin panels, cards, tables, and sidebars.
- Reserve hero-scale typography for public hero sections only.
- Keep letter spacing at `0` unless a specific logo/brand asset requires otherwise.
- Use sentence case for UI labels and messages unless a domain term requires capitalization.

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

Spacing rules:
- Use tighter spacing for admin and client operational surfaces.
- Use larger vertical rhythm on public content pages only when readability benefits.
- Fixed-format elements such as boards, toolbars, counters, tiles, and action rows need stable dimensions so content changes do not shift layout unexpectedly.
- Do not nest UI cards inside other cards.

### Elevation

```css
--shadow-sm:   0 1px 2px rgba(0,0,0,.06)
--shadow-md:   0 4px 12px rgba(0,0,0,.08)
--shadow-lg:   0 8px 24px rgba(0,0,0,.12)
--shadow-xl:   0 16px 48px rgba(0,0,0,.16)
```

Dark theme overrides shadow opacity to preserve perception at lower contrast.

---

## Component Principles

All components must be workflow-oriented and authorization-aware.

Rules:
- Components render state; application services enforce business rules.
- UI components must not call domain aggregates or repositories directly.
- Components must expose loading, empty, success, warning, error, disabled, and permission-denied states where the workflow can reach them.
- Commands use clear buttons with icons where common icons exist.
- Binary values use toggles or checkboxes.
- Numeric values use inputs, steppers, or sliders depending on precision.
- Mode selection uses segmented controls or tabs.
- Long option sets use searchable lists or dedicated selection pages instead of dropdown-heavy flows.
- Destructive actions require explicit confirmation copy tied to the affected resource.
- Repeated items may use cards; page sections should remain unframed layouts or full-width bands.

Component naming:
- Shared primitives use the `Flow` prefix in code (`FlowButton`, `FlowInput`, `FlowDataGrid`).
- Public website primitives use explicit public names (`PublicNav`, `PublicButton`, `HeroSection`).
- Component names should describe UI responsibility, not module internals.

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

## Iconography

Use simple line icons that support fast scanning in dense operational surfaces.

Rules:
- **Icons come only from the self-hosted FlowOS pack (the `FlowIcon` component); see `docs/ui/ui-system-spec.md` §2.** Never depend on an externally-loaded icon font (Material Icons, Radzen `rzi`, Font Awesome): the CSP (`font-src 'self'`) blocks remote fonts, so the ligature degrades to raw text in the button. Add a new glyph to `FlowIcon` rather than reaching for an external font.
- Use a single icon style per surface.
- Icons in buttons must have accessible names via visible text, `aria-label`, or tooltip.
- Add the missing glyph to the FlowOS pack rather than inventing a one-off custom icon for a concept the pack should cover.
- Pair status icons with text for warning, error, success, and disabled states.
- Do not use decorative icons to replace required labels in unfamiliar workflows.
- Use tenant branding assets only for logo/identity placement, not for functional command icons.

Icon sizing:
- Admin/client toolbar icon: 16-20 px.
- Navigation icon: 18-22 px.
- Public feature icon: 24-32 px.
- Status icon in inline message: align with text line height.

---

## Product Language and Terminology

Product language must be clear, direct, and localization-ready. UI copy should help users decide what to do next, not describe the system implementation.

Canonical terms:

| Use | Avoid |
|---|---|
| Studio | Tenant when speaking to studio users or clients |
| Client | Customer, user, member when the person books or attends classes |
| Class | Event/session for public/client-facing class offers |
| Session | A scheduled occurrence of a class in admin/instructor context |
| Booking | Reservation |
| Membership | Subscription/pass/package when not legally or commercially precise |
| Visit | Credit when referring to attendance consumption |
| Payment | Transaction when speaking to non-technical users |
| Reward | Bonus when tied to gamification |
| Settings | Configuration in user-facing navigation |
| Integration | Connector/provider setup when exposed as a product area |

Role terms:
- Use `Studio owner`, `Studio admin`, `Receptionist`, `Instructor`, `Client`, and `Platform admin` in user-facing copy.
- Use code role names such as `StudioOwner` only in technical documentation or permission mapping.

Tenant language:
- In user-facing UI, say "studio" or the actual studio name.
- In engineering and architecture docs, use "tenant" when discussing isolation, scope, or data ownership.

Action labels:
- Prefer verbs: `Book`, `Cancel booking`, `Mark attendance`, `Renew membership`, `Retry payment`.
- Avoid vague labels: `Submit`, `OK`, `Proceed`, `Manage` when the action can be specific.
- Confirmation actions should repeat the consequence: `Cancel booking`, `Refund payment`, `Suspend studio`.

---

## User-Facing Message Standards

Messages must identify what happened, why it matters, and what the user can do next.

### Error and validation messages

Rules:
- State the problem in plain language.
- Include the next action when one exists.
- Do not expose internal exception names, stack traces, provider secrets, IDs, or raw policy names.
- For tenant-scoped failures, do not reveal whether another tenant has a matching resource.
- Keep validation messages near the affected field or workflow step.

Format:

```text
<What happened>. <What to do next>.
```

Examples:
- `This class is full. Join the waitlist or choose another class.`
- `This membership cannot be used for the selected class. Choose another membership or buy a new one.`
- `Payment was not completed. Retry payment or contact the studio.`
- `Telegram account is not linked yet. Link your account before opening this booking.`

### Success messages

Rules:
- Confirm the completed outcome, not the button click.
- Include follow-up context when useful.
- Avoid excessive celebration in operational/admin surfaces.

Examples:
- `Booking confirmed. A reminder will be sent before class.`
- `Attendance saved. Membership visits will be updated automatically.`
- `Payment received. Membership is active.`

### Warning and confirmation messages

Rules:
- Warnings must be actionable and tied to risk.
- Confirmation copy must name the affected resource and consequence.
- Destructive or financial actions require explicit confirmation.

Examples:
- `Changing this session affects existing bookings. Review affected clients before saving.`
- `Cancel booking for Olena Kovalenko? The visit will not be consumed.`
- `Refund this payment? This does not cancel the related membership automatically.`

### Notification language

Rules:
- Keep reminders short and useful.
- Include tenant/studio identity in client-facing notifications.
- Use one primary action per notification.
- Do not send noisy engagement copy for operationally important messages.
- Telegram messages must deep-link to Web UI or Mini App for complex actions.

Examples:
- `Zen Studio: Your yoga class starts tomorrow at 18:00. View booking.`
- `Zen Studio: Your membership expires in 3 days. Renew membership.`
- `Payment link for Zen Studio membership. Pay securely.`

---

## Localization-Ready Standards

Minimum locale: `uk-UA`.

Rules:
- All user-facing strings must come from localization resources once implemented.
- Do not concatenate translated sentence fragments.
- Use placeholders for dynamic values: `{StudioName}`, `{ClassName}`, `{StartTime}`.
- Keep date, time, currency, and number formatting culture-aware.
- Avoid idioms, jokes, slang, and culturally dependent metaphors.
- Avoid hardcoded plural logic in UI components.
- UI layouts must tolerate text expansion in Ukrainian and future locales.
- Error codes remain stable technical identifiers; localized messages can change.

Message resource guidance:
- Resource keys should describe meaning, not English copy.
- Example: `Booking.ClassFull.Actionable` instead of `ThisClassIsFull`.
- Channel-specific variants are allowed when length or interaction differs, for example Web vs Telegram.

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
- Touch targets should be at least 44 x 44 px on mobile where layout permits.
- Text must not overlap adjacent content at mobile or desktop breakpoints.
- Buttons and compact controls must preserve readable labels in Ukrainian-length strings.
- Focus order must follow visual/workflow order.
- Critical workflows must remain usable without hover.

---

## References

- `docs/product/branding.md` — brand direction, tenant branding model, light/dark token strategy
- `docs/product/ux-ia.md` — page inventory, UX principles, landing motion guidelines
- `docs/product/personas-and-workflow-journeys.md` — role intent and workflow priorities
- `docs/product/information-architecture.md` — route groups, navigation visibility, and Telegram handoff rules
- `docs/patterns/blazor-patterns.md` — Blazor component composition and styling patterns
- `docs/architecture/stack.md` — Radzen listed under UI component library
