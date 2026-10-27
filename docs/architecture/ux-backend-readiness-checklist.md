# UX-to-Domain Capability Mapping and Backend Readiness Checklist

Trace ID: TRC-UX-BACKEND-MAPPING-001
Parent epic: #370

## Purpose

Every non-trivial UX, channel, growth, integration, gamification, booking, or notification feature must be mapped to backend capabilities before frontend or adapter implementation begins.

This document defines the mapping format and the backend readiness checklist that implementation tasks must satisfy before a feature is considered ready for frontend development.

---

## Required Design Order

Follow this sequence for every new product area or UX feature:

```text
1. Ubiquitous language — define terms used by the business in this feature
2. Bounded context — identify owning context(s)
3. Business workflow — describe trigger, actors, happy path, alternatives, failures
4. Aggregate root — identify the aggregate that enforces invariants
5. Domain events — define events produced by state changes
6. Commands and queries — define application-layer contracts
7. Typed errors — enumerate expected failure cases as dot-keyed strings
8. Tenant rules — document tenancy scope and isolation requirements
9. Read models — identify projection needs for queries and UI
10. Public exposure — document which operations are exposed to unauthenticated or cross-tenant surfaces
11. Persistence impact — summarize table/schema changes required
12. Test focus — identify invariants, edge cases, and tenant isolation scenarios to test
```

---

## UX-to-Domain Mapping Format

For each UX feature, complete the following:

```text
Feature name:
UX surface(s): [Web / Telegram / Mobile / Public / Admin]

Bounded context: <context name>
Aggregate root: <aggregate name>
Entities involved: <list>
Value objects: <list>

Business workflow: <one-line description>
Trigger: <user action or system event>
Actors: <who initiates>
Preconditions: <required state before trigger>
Happy path: <ordered steps>
Alternative paths: <non-error deviations>
Failure cases: <typed error keys>

Commands: <list of CommandName>
Queries: <list of QueryName>
Domain events produced: <list of EventName>
Domain events consumed: <list of EventName>

Typed errors:
- <context.error_key> — <description>

Tenant rules:
- <rule>

Read models required:
- <ReadModelName> — <purpose>

Public exposure: [None / Read-only / Write / Auth-gated]
Public exposure rules: <if applicable>

Persistence impact:
- <table/schema changes>

Test focus:
- <invariant to test>
- <tenant isolation scenario>
- <edge case>
```

---

## Backend Readiness Checklist

A feature is backend-ready when all items below are satisfied. This checklist gates frontend and adapter implementation.

### Domain Design

- [ ] Ubiquitous language terms are defined or reference existing glossary.
- [ ] Owning bounded context is identified and correct.
- [ ] Aggregate root is identified and responsible for all invariants in scope.
- [ ] Domain events are defined in past tense and include `TenantId`.
- [ ] Typed errors are documented as dot-keyed strings (e.g. `booking.class_is_full`).
- [ ] Tenant isolation rules are documented.

### Application Layer

- [ ] Commands are defined for all state-changing operations.
- [ ] Queries are defined for all read operations required by UX.
- [ ] Command handlers follow load → call → persist → publish pattern.
- [ ] Result types are used for expected business failures (no exceptions for normal cases).

### Read Models and Projections

- [ ] Read models required by UX are identified.
- [ ] Projection sources (events or EF queries) are documented.
- [ ] Cross-context read requirements are identified and routed through contracts.

### Public and Cross-Channel Exposure

- [ ] Operations needed by Telegram, PWA, or public surfaces use the same application contracts as Web.
- [ ] Public read endpoints are tenant-scoped or explicitly documented as cross-tenant.
- [ ] Unauthenticated access boundaries are explicit.

### Tenant Safety

- [ ] All tenant-owned entities include `TenantId`.
- [ ] Queries are scoped to the requesting tenant.
- [ ] Events include `TenantId`.
- [ ] Tests include a tenant isolation scenario.

### Tests

- [ ] Unit tests cover all aggregate invariants.
- [ ] Unit tests cover all typed error paths.
- [ ] Integration tests cover command → persist → event flow.
- [ ] Tenant isolation is tested in at least one scenario per aggregate.

---

## Domain Design Output Template

When proposing a new feature domain design, produce:

```text
Bounded context:
Aggregate root:
Entities:
Value objects:
Commands:
Queries:
Events produced:
Events consumed:
Typed errors:
Tenant rules:
Read models:
Persistence impact:
Test focus:
Open questions:
```

This output must be included in the implementation task issue or linked design document before development begins.

---

## Mapping Examples

### Example: Client books a class (Web + Telegram)

```text
Feature name: Book a class
UX surface(s): Web, Telegram, Public

Bounded context: Booking
Aggregate root: Booking

Commands: CreateBookingCommand
Queries: GetAvailableSlotsQuery, GetClientBookingsQuery
Events produced: BookingCreated, WaitlistEntryCreated
Events consumed: SlotCapacityChanged (membership validity is a synchronous `IMembershipValidationPort` query, not an event)

Typed errors:
- booking.class_is_full
- booking.cancellation_window_expired
- membership.visits_exhausted
- tenant.suspended

Tenant rules:
- Booking aggregate requires TenantId.
- Slot must belong to the same tenant.
- Membership must belong to the same tenant.

Read models: AvailableSlotReadModel, ClientBookingListReadModel
Public exposure: Read-only slot availability is public; booking requires authentication.
```

---

## References

- [Domain Design Process](domain-design-process.md)
- [Bounded Contexts](../domain/bounded-contexts.md)
- [Domain Workflows](../domain/workflows.md)
- [First Vertical Slice Blueprint](domain/first-vertical-slice-blueprint.md)
