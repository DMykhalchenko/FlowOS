# Design Policy

> **Scope:** Radzen-vs-custom strategy, component principles, product language, message standards, and localization. **Token values are NOT here** — they live in [`design-tokens.md`](design-tokens.md) (source of truth: `src/Web/FlowOS.Web/wwwroot/css/radzen-theme.css :root`). Accessibility rules live in [`contracts/accessibility-responsive.md`](contracts/accessibility-responsive.md); icon rules in [`icon-system-spec.md`](icon-system-spec.md). On conflict, those win.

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

> **Tokens moved.** The former "Design Tokens" section (palette, colour, typography, spacing, elevation) is superseded by [`design-tokens.md`](design-tokens.md). Components never hardcode colours, font sizes, or spacing — use the washi tokens. Tenant colours: `--color-tenant-primary` is the only required tenant colour, `--color-tenant-accent` optional; both must pass accessibility checks before activation and must not redefine semantic feedback states.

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

> **Iconography** is governed by [`icon-system-spec.md`](icon-system-spec.md) and `component-canon.md` §8 — icons come only from the self-hosted `FlowIcon` pack (CSP `font-src 'self'` blocks remote icon fonts; add a glyph rather than reaching for an external font).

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

> To be folded into the landing page spec (`pages/index/`) in Phase 3. Retained here until then.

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

## References

- `docs/product/branding.md` — brand direction, tenant branding model, light/dark token strategy
- `docs/product/personas-and-workflow-journeys.md` — role intent and workflow priorities
- `docs/product/information-architecture.md` — route groups, navigation visibility, and Telegram handoff rules
- [`design-tokens.md`](design-tokens.md) — token names and values (source of truth)
- [`contracts/accessibility-responsive.md`](contracts/accessibility-responsive.md) — WCAG 2.1 AA + responsive baseline
