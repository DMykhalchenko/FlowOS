# Frontend Architecture and Client Experience

Trace IDs: TRC-FRONTEND-CLIENT-UX-001
Related: #350

## Purpose

Define the client-experience contract that sits **below** page-level UX and **above** component implementation. This document is the frontend-architecture index: it states how the existing UI specs compose, and it fills the cross-cutting gaps they do not own — interaction patterns, client-side validation, motion, and client state.

It does not implement components and it does not restate rules owned elsewhere. Where another spec is authoritative, this document references it.

## Contract Boundary

- UI calls application/API contracts; it never contains business rules. Business validation stays server-authoritative (see `docs/ui/data-access-patterns.md`).
- Client-side behavior defined here is for immediate feedback, perceived quality, and consistency only.
- Navigation visibility is not authorization; direct routes still require server-side policy checks (see `docs/ui/authentication-authorization.md`).
- Tenant-owned client state is scoped by active tenant context and must not be cached globally.

## Documentation Composition

`#350` scope is satisfied by composing the specs below. This document owns only the rows marked **(this doc)**.

| Concern | Owning spec |
|---|---|
| Layout system, app shell, page archetypes, responsive rules | `docs/ui/ui-system-spec.md`, `docs/ui/_archive/page-specifications.md` |
| Component families, states, dialog/confirmation rules | `docs/ui/component-catalog.md` |
| Loading, spinner, progress, skeleton states | `docs/ui/loading-and-progress-spec.md` |
| Accessibility baseline, responsive breakpoints, visual stability | `docs/ui/accessibility-responsive.md` |
| Data fetching, pagination, mutations, server-error display, retry/caching | `docs/ui/data-access-patterns.md` |
| Design tokens, product language, user-facing message standards, motion principles | `docs/ui/design-system.md` |
| **Interaction patterns: tooltip / placeholder / help-text / inline-message decision model** | **(this doc)** |
| **Client-side validation contract** | **(this doc)** |
| **Motion and animation system (application transitions beyond the landing page)** | **(this doc)** |
| **Client state model** | **(this doc)** |
| **Microcopy application rules for actions and inline guidance** | **(this doc)**, extending `design-system.md` |

## Interaction Patterns

A field-level explanation must use exactly one primary mechanism. Pick by permanence and length:

| Mechanism | Use when | Constraints |
|---|---|---|
| Placeholder | A short *example* of the expected value | Never an instruction; disappears on input; never the only label; not for required-format rules |
| Persistent helper text | A *rule* the user needs while typing (format, constraint) | Always visible; required instead of placeholder when the rule must persist |
| Help icon + tooltip | Secondary, optional context that would clutter the field | Must be reachable by hover, focus, and tap; never hides information required to complete the field |
| Inline validation message | The state of the current value (error/success/warning) | Replaces neither label nor helper text; appears near the field; see validation contract |

Rules:
- A tooltip must never carry information required to complete an action; required guidance is persistent.
- Tooltip body is short (single concept). Longer content belongs in helper text or a details panel.
- On touch devices, hover-only affordances must have a tap equivalent.
- One field shows at most one inline message at a time; precedence is error > warning > success.

## Client-Side Validation Contract

Client validation is immediate feedback only; the server remains authoritative. Server problem-details display is owned by `docs/ui/data-access-patterns.md`.

Timing:
- Validate a field on blur and on submit; do not show errors while the user is first typing into an untouched field.
- After a field has errored once, re-validate on input so the user sees recovery.
- Validate the whole form on submit.

Submit failure:
- Block submission, keep all entered input, and move focus to the first invalid field.
- Show a form-level summary only when errors are off-screen or span multiple sections; otherwise rely on inline field messages.

Categories every form spec must address:
- required fields
- format and length constraints
- async/server-confirmed checks (e.g. uniqueness, booking conflict, duplicate detection) — show a pending state on the field while in flight
- mapping of server problem-details back to the originating field (fallback to form-level when no field maps)

## Motion and Animation System

Design-system motion principles and landing-page motion are authoritative for brand/marketing; `loading-and-progress-spec.md` owns reduced-motion for waits. This section defines **application** motion.

Default durations: micro-interactions 100–150 ms, standard transitions 200–300 ms; ease-out for entrance, ease-in for exit.

| Surface | Motion |
|---|---|
| Route transition | Brief content fade/slide; no layout jump |
| Modal / dialog | Scale-and-fade in, fade out; backdrop fades |
| Dropdown / popover / tooltip | Short fade or fade-slide; no bounce |
| Toast / alert | Slide-in from a fixed edge, auto-dismiss with pause-on-hover |
| Loading transition | Owned by `loading-and-progress-spec.md` |
| Celebration (gamification, feedback submitted) | Optional, brief, non-blocking; never delays the next action |

Reduced motion (`prefers-reduced-motion`): replace movement and celebration animation with instant state changes or a minimal opacity change. No essential information may depend on motion.

## Client State Model

Query/server cache, tenant-scoped cache keys, and cache invalidation are owned by `docs/ui/data-access-patterns.md`. This section defines the non-server client state and its lifetime.

| State | Scope / lifetime | Rules |
|---|---|---|
| User session | App session | Source of identity/role for UI gating; never the authorization decision |
| Tenant context | Until tenant switch | Switching tenant clears tenant-scoped UI and query state |
| Page/view state | Per page instance | Discarded on navigation unless intentionally persisted |
| Form state | Per form instance | Preserved across validation failures; cleared on success/cancel |
| Filter / sort / pagination / search | Per list | Persisted in URL/query state when shareable or reload-stable (see data-access pagination) |
| Notification state | App session | Read/unread is low-risk and may update optimistically |
| Pending / retry state | Per in-flight action | Drives disabled/pending affordance; reconciled from server for payment and provider callbacks |

- Tenant-owned state must never be combined across tenants.
- Optimistic updates are limited to low-risk UI state (per data-access mutation rules); payment, attendance, role, and tenant state are pessimistic.

## Microcopy Application Rules

User-facing message standards, tone, and localization are owned by `docs/ui/design-system.md`. This document adds application rules:

- Buttons name the action and its object (verb + noun); avoid bare "OK"/"Submit" for consequential actions.
- Destructive confirmations state the consequence and name what is affected (see component-catalog dialog rules).
- Empty states say what the area is for and offer the primary action to fill it.
- Success/warning/error messages are localized, actionable, and never expose stack traces, raw exception names, tokens, secrets, or provider payloads.
- All action, hint, tooltip, validation, and status strings are localization-ready (no concatenation, no embedded formatting assumptions).

## Accessibility and Keyboard

Authoritative baseline: `docs/ui/accessibility-responsive.md`. Interaction-specific requirements:
- Tooltips and popovers are reachable and dismissible by keyboard.
- Focus moves to the first invalid field on submit failure and to opened dialogs on open; focus returns to the trigger on close.
- Motion and celebrations respect `prefers-reduced-motion`.

## Follow-Up Implementation Tasks

- Build the validation primitive (blur/submit timing, focus-first-invalid, problem-details-to-field mapping) shared across forms.
- Build the interaction set: helper text, help-icon tooltip, placeholder usage lints/guidance.
- Build the application motion utilities (route/modal/dropdown/toast transitions) with a reduced-motion switch.
- Build the client state primitives (tenant-context reset hook, form-state preservation, URL-synced list state).
- Add UI tests for validation timing, focus-on-failure, reduced-motion fallback, and tenant-switch state reset.

## References

- `docs/ui/README.md`
- `docs/ui/design-system.md`
- `docs/ui/component-catalog.md`
- `docs/ui/data-access-patterns.md`
- `docs/ui/loading-and-progress-spec.md`
- `docs/ui/accessibility-responsive.md`
- `docs/ui/_archive/page-specifications.md`
- `docs/ui/ui-system-spec.md`
