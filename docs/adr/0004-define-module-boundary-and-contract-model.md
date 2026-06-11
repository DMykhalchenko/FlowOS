# ADR-0004: Define Module Boundary and Contract Model

- Status: Accepted
- Date: 2026-05-29
- Trace ID: TRC-ADR-0004

## Context

FlowOS depends on strong modular boundaries to stay maintainable as a modular monolith.
Without explicit contract and ownership rules, internal coupling and boundary erosion would weaken delivery speed, testability, and tenancy safety.

## Decision

Module internals remain private.
Cross-module communication uses contracts, events, and public application boundaries only.

Boundary rules:

- No direct module-to-module references to another module's domain entities or internals.
- `FlowOS.Web` composes UI/API and application endpoints, but does not own business rules.
- `FlowOS.BuildingBlocks` contains shared primitives only (for example tenant, result/error, identifiers, shared contracts).
- Module contracts/events are stable integration surfaces and must be versioned/evolved intentionally.
- Each module owns its own data and behavior; ownership is not shared by direct internal coupling.

## Considered Options

- Strict module boundaries with contracts/events (selected)
- Shared internal entity access across modules (rejected)
- Web/UI-driven business logic orchestration (rejected)

## Consequences

Positive:

- Lower coupling and clearer ownership boundaries.
- Safer parallel development across modules.
- Better support for event-driven cross-module workflows and long-term maintainability.

Trade-offs:

- Requires explicit contract design and evolution discipline.
- Some workflows require additional integration events/contracts instead of direct calls.

## Rollback / Revisit Criteria

Revisit only if:

- boundary model creates proven delivery bottlenecks that cannot be solved within contract/event patterns,
- or architecture scope changes substantially and is approved at governance level.

Any relaxation of module boundary rules requires a new ADR with explicit risk and rollback plan.

## Related Documents

- `AGENTS.md`
- `docs/architecture/solution-structure.md`
- `docs/architecture/module-boundaries.md`
- `docs/architecture/domain-design-process.md`
- `docs/architecture/sdlc.md`
