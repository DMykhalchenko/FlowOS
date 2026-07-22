# Component Catalog Blueprint

> **SUPERSEDED for display rules** by [`component-canon.md`](../component-canon.md) (TRC-UI-CONTROLS-001). The component-family inventory below is still a useful list, but the authoritative look/behaviour of each control lives in the canon. When they disagree, the canon wins.

Trace IDs: TRC-UI-BLUEPRINT-001
Related: #320

## Purpose

Define reusable Web UI component families and usage rules for future implementation.

## Component Families

| Family | Components | Usage |
|---|---|---|
| Shell | `FlowAppShell`, `FlowTopBar`, `FlowSidebar`, `FlowBreadcrumbs`, `FlowTenantSwitcher`, `FlowUserMenu` | Shared app layout and navigation. |
| Public | `PublicNav`, `HeroSection`, `SectionBlock`, `PublicButton`, `PublicBookingCta`, `ClassCard`, `InstructorCard`, `Footer` | Tenant public website and landing pages. |
| Data | `FlowDataGrid`, `FlowTableToolbar`, `FlowPagination`, `FlowFilterBar`, `FlowSearchBox`, `FlowEmptyState` | Admin/client list pages. |
| Forms | `FlowForm`, `FlowInput`, `FlowSelect`, `FlowDatePicker`, `FlowValidationSummary`, `FlowFieldError` | Command forms and filters. |
| Actions | `FlowButton`, `FlowIconButton`, `FlowSplitAction`, `FlowConfirmAction` | Commands and destructive actions. |
| Feedback | `FlowAlert`, `FlowToast`, `FlowInlineStatus`, `FlowLoadingState`, `FlowSkeleton`, `FlowErrorState` | System and workflow feedback. |
| Navigation | `FlowTabs`, `FlowSegmentedControl`, `FlowMobileNav`, `FlowDrawerNav` | Workspaces and responsive navigation. |
| Cards | `FlowSummaryCard`, `FlowMetricCard`, `FlowBookingCard`, `FlowMembershipCard`, `FlowPaymentStatusCard` | Repeated summary units. |

## Naming Rules

- Shared primitives use `Flow` prefix.
- Public website components use explicit public names.
- Component names describe UI responsibility, not module internals.
- Wrapper components centralize token and Radzen overrides.

## State Contract

Reusable components should support the states they can naturally display:
- loading
- empty
- disabled
- readonly
- validation error
- permission denied
- destructive confirmation
- success/failure feedback

## Dialog and Confirmation Rules

- Modal dialogs are not primary workflow containers.
- Confirmation dialogs are allowed for destructive or irreversible actions.
- Multi-step business workflows use dedicated pages or panels.
- Confirmation copy must name the resource and consequence.

## Blazor Component Conventions

FlowOS is **Blazor Server, `InteractiveServer` only** — no WebAssembly/`InteractiveAuto`. State is read through per-module `I*AdminClient` services injected into pages (scoped service + cascading auth state), not a global store. Do **not** introduce Fluxor/Redux, SignalR hubs, or browser-storage state libraries without an ADR — they are heavier than this app needs and conflict with the modular-monolith boundaries.

Conventions for new interactive components and pages:

- **Large lists:** use `Virtualize` (or `FlowDataGrid` paging) for unbounded tenant data — client/booking/payment lists can grow large. Give repeated rows a stable `@key`. Override `ShouldRender` only with a measured reason.
- **Lifecycle & disposal:** components that hold a `Timer`, `DotNetObjectReference`, or JS-interop handle implement `IAsyncDisposable` and dispose them. Trust the null annotations; resolve tenant via the cascading `Task<AuthenticationState>` as the existing admin pages do.
- **Resilience:** the app shell already wraps page content in an `ErrorBoundary`. Pages still render their own `forbidden` / `loading` / `empty` states explicitly (see the State Contract above) rather than relying on the boundary for expected conditions.
- **Render mode:** pages are interactive via the app's default `InteractiveServer` mode; do not annotate per-page `@rendermode` unless a page genuinely needs to differ.

## Implementation Follow-Ups

- Build shell primitives.
- Build data grid/list template components.
- Build form and validation wrappers.
- Build status/empty/loading patterns.
- Build responsive navigation primitives.
