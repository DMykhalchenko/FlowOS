# ADR-0001: Adopt Modular Monolith

- Status: Accepted
- Date: 2026-05-29
- Trace ID: TRC-ADR-0001

## Context

FlowOS is an early-stage product that must move quickly while preserving strong long-term architecture boundaries.
The canonical stack is based on .NET 10, ASP.NET Core, and Blazor Web App, with module boundaries defined in architecture documentation.
The platform must stay SaaS-ready without adding unnecessary operational complexity.

## Decision

FlowOS starts as a **modular monolith**, not microservices.

Implementation baseline:

- Runtime and web stack remain `.NET 10` + `ASP.NET Core / Blazor Web App`.
- Business capabilities are organized into bounded modules with explicit boundaries.
- Deployment is a single deployable application composition with internal modular separation.
- Introducing microservices later is **explicitly prohibited** unless approved through a future ADR.

## Considered Options

- Modular monolith (selected)
- Microservices from day one (rejected)

## Consequences

Positive:

- Lower operational overhead for the current team and product stage.
- Simpler debugging, observability, and release management.
- Faster vertical delivery while preserving module boundaries.

Trade-offs:

- Requires discipline to keep module boundaries strict inside one deployment unit.
- Some future extraction work may be needed if specific modules later justify separate services.

## Rollback / Revisit Criteria

Revisit this decision only when measurable constraints justify it, such as:

- sustained independent scaling needs for specific modules,
- strict isolation/regulatory requirements not satisfied by the modular monolith,
- or team/operational maturity that can support distributed systems.

Any move toward microservices requires a new ADR with cost, risk, migration, and rollback analysis.

## Related Documents

- `AGENTS.md`
- `docs/architecture/stack.md`
- `docs/architecture/solution-structure.md`
- `docs/architecture/module-boundaries.md`
- `docs/architecture/sdlc.md`
