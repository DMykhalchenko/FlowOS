# Blazor Patterns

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

## Anti-Patterns

- booking/payment/gamification rules inside Razor components
- direct cross-module data mutations from UI
- bypassing application command/query boundaries
- large unstructured style blocks mixed with component logic
- UI that works only on desktop or only in one theme
- modal-driven flows for core user tasks
- excessive dropdown usage that harms discoverability or mobile usability
