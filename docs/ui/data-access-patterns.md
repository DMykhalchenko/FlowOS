# UI Data Access Patterns

Trace IDs: TRC-UI-BLUEPRINT-001
Related: #320

## Purpose

Define frontend data access, pagination, loading states, caching, validation, and error handling expectations for Web UI implementation.

## Contract Boundary

- UI calls API/application contracts.
- UI does not call repositories, domain aggregates, or module internals.
- Business validation remains server/application authoritative.
- Client-side validation is for immediate feedback only.

## Tenant-Scoped Data

- Cache keys must include tenant context for tenant-owned resources.
- Tenant switch clears tenant-scoped query cache.
- Cross-tenant data must never be inferred or combined in client state.
- Platform/global routes use separate global-scope caches.

## Paginated Lists

List pages use paged API contracts with:
- `page`
- `pageSize`
- optional search term
- filters
- sorting

UI specs for every list must define:
- default sort
- available filters
- search behavior
- empty state
- loading state
- partial failure behavior
- page size options
- whether filters persist in URL/query state

## Loading States

| State | Expected UI |
|---|---|
| Initial load | Page-level skeleton or focused loading state. |
| Background refresh | Preserve current content and show subtle refresh status. |
| Mutation pending | Disable affected action and show progress near action. |
| Partial failure | Keep available data; show inline retry for failed region. |
| Full failure | Error state with retry and safe support path. |

## Mutations

Mutation specs must define:
- command/API endpoint
- optimistic or pessimistic behavior
- disabled/pending state
- validation handling
- success message
- error message
- cache invalidation or refresh rules

Default:
- Use pessimistic mutations for payment, attendance, tenant state, role changes, and destructive actions.
- Optimistic updates are allowed only for low-risk UI state such as marking notifications read, when server reconciliation is clear.

## Error Handling

Use localized user-facing problem details when available.

Rules:
- Show actionable copy.
- Do not expose stack traces, raw exception names, tokens, secrets, or provider payloads.
- Preserve user input after validation failure.
- Keep field errors near fields.
- Use page-level errors only when the full page cannot render safely.

## Retry and Caching

- Retrying is allowed for idempotent reads.
- Retrying mutations must respect idempotency and server command rules.
- Payment and provider callback states should be refreshed from server state, not guessed locally.
- Cache invalidation must be scoped to resource and tenant.

## Follow-Up Implementation Tasks

- Define shared query/mutation helper patterns.
- Build paginated list template.
- Build problem-details-to-UI-message mapping.
- Build tenant-aware cache key utilities.
- Add UI tests for pagination, filtering, loading, empty, error, and tenant-switch cache reset.
