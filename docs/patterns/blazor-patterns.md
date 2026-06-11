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

## Anti-Patterns

- booking/payment/gamification rules inside Razor components
- direct cross-module data mutations from UI
- bypassing application command/query boundaries
- large unstructured style blocks mixed with component logic
- UI that works only on desktop or only in one theme
- modal-driven flows for core user tasks
- excessive dropdown usage that harms discoverability or mobile usability
