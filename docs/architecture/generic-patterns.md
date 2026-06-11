# Generic Patterns

Trace ID: TRC-GENERIC-PATTERNS-001

FlowOS should use C# generics where they improve consistency and type safety.

## Recommended Patterns

- `Result<T>`
- `PagedResult<T>`
- `Entity<TId>`
- `AggregateRoot<TId>`
- `DomainEvent<TAggregateId>`
- `AuditableEntity<TId>`
- `TenantEntity<TId>`

## When Generics Are Encouraged

- repeated cross-module patterns with consistent shape
- strongly-typed identifiers and reusable domain infrastructure
- typed result envelopes and pagination models

## When Generics Become Overengineering

- single-use abstractions with no reuse value
- generic layers hiding business meaning
- reflection-heavy patterns for core transactional flows

## Generic Blazor Guidance

- use generic components for reusable UI primitives (tables/selectors/forms)
- avoid generic components for complex business-specific workflows where explicit components are clearer

## Examples

- `Result<BookingDto>` for command outcomes
- `PagedResult<ClientListItem>` for tenant-scoped listings
- `TenantEntity<Guid>` for tenant-owned base contracts
