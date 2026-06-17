# Blazor Patterns

Trace ID: TRC-PATTERN-BLAZOR-001


## Purpose

Define UI composition boundaries for FlowOS custom website and admin/client areas.

## Core Rules

- keep business logic out of components
- components call application endpoints/services only
- domain rules remain in module application/domain layers
- separate public site, client area, and admin area concerns

## Composition Pattern

- use feature-oriented pages per module area
- keep shared UI primitives in common component libraries
- prefer explicit view models over direct entity binding
- do not use modal dialogs as default workflow containers
- avoid dropdown-first interaction design when clearer controls are possible

## Styling Pattern

- keep styles in dedicated stylesheet file(s) per feature/component area
- avoid scattered inline styles in Razor markup
- keep reusable design tokens (colors, spacing, typography) centralized
- organize styles for maintainability (for example: `site`, `landing`, `admin`, `components`)
- include theme tokens/variables for both light and dark themes
- keep responsive rules explicit for key breakpoints and component states

## Validation Pattern

- UI validates for UX feedback
- server-side/application validation is the source of truth
- map validation errors into consistent UI messages

## State and Data Pattern

- avoid global mutable state for tenant/business data
- load tenant-scoped data per request/context
- protect privileged admin actions with authorization checks

## Radzen Component Library

Radzen Blazor is used exclusively in the admin and client areas. It is not used on the public website.

**Usage rules:**
- Always wrap Radzen components in FlowOS wrapper components (`<FlowDataGrid>`, `<FlowInput>`, etc.) rather than using Radzen components directly in page code. Wrappers apply design token overrides centrally.
- Override Radzen styles only via CSS custom property injection in `radzen-theme.css`. Never patch Radzen markup or source.
- Do not use Radzen built-in theme presets — FlowOS design tokens are the single source of truth.
- When a Radzen component cannot be token-overridden to match the design spec, replace it with a custom component and add a comment: `// Workaround: Radzen <Component> does not support X — replaced with custom implementation`.
- Keep Radzen version pinned; upgrade explicitly with a changelog review. Radzen API changes may silently break token overrides.
- Current pin: `Radzen.Blazor` `10.4.7` in `src/Web/FlowOS.Web/FlowOS.Web.csproj`; wrapper and token override changes must be reviewed against that package version.

**Radzen IS NOT used for:**
- Public website, landing pages, or any page with custom brand motion requirements
- Any component where FlowOS brand differentiation demands unique shape or behaviour beyond token overrides

## Adaptive Island Navigation

`MainLayout.razor` uses a **floating horizontal dock** (`flow-nav-island`) fixed to the bottom-center of the viewport for studio-staff navigation on desktop (≥761px). On mobile (≤760px) the existing bottom-nav bar takes over.

### Key invariants

- **Order never changes at runtime.** `StaffNavItems` is a `static readonly` list; only the visible/overflow boundary shifts per breakpoint.
- **C# is viewport-blind.** No `IJSRuntime` interop, no resize events, no `_isOverflowed` state. The breakpoint logic lives entirely in `app.css`.
- **Priority classes encode position.** Each island button carries `nav-prio-N` (1-based) on the primary island and `nav-ovf-N` on the overflow panel copy. CSS media queries show/hide the correct set:
  - ≥1440px: prio 1–9 visible, ovf 10–11 shown
  - 1024–1439px: prio 1–6 visible, ovf 7–11 shown
  - 761–1023px: prio 1–5 visible, ovf 6–11 shown
- **Overflow via `<details>`/`<summary>`.** No JS open/close state. Browser manages the toggle natively; the panel closes on Blazor navigation because component re-render regenerates the DOM node, resetting `open`.
- **DOM duplication is intentional.** Each staff item appears twice — once with `nav-prio-N`, once with `nav-ovf-N`. CSS hides one set per breakpoint. Changing order requires editing only `StaffNavItems[]`.

### Floating panel ("phantom tier") effect

The overflow panel is positioned `bottom: calc(100% + 10px)` relative to the ⋮ button, creating a transparent gap between the island and the panel. This gap is the page content showing through — no special overlay needed. The panel slides in via a short `@keyframes nav-overflow-in` (opacity + translateY) for perceived depth.

### Hysteresis

Pure CSS media queries do not support hysteresis (different enter/exit thresholds). The discrete breakpoints above are jitter-free in practice; if continuous-resize flicker is observed at a boundary, a small `ResizeObserver`-based Blazor interop can be added — but is not currently needed.

## Anti-Patterns

- booking/payment/gamification rules inside Razor components
- direct cross-module data mutations from UI
- bypassing application command/query boundaries
- large unstructured style blocks mixed with component logic
- UI that works only on desktop or only in one theme
- modal-driven flows for core user tasks
- excessive dropdown usage that harms discoverability or mobile usability
