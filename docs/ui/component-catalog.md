# Component Catalog Blueprint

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

## Implementation Follow-Ups

- Build shell primitives.
- Build data grid/list template components.
- Build form and validation wrappers.
- Build status/empty/loading patterns.
- Build responsive navigation primitives.
