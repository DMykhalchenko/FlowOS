# Domain Design Process

Trace ID: TRC-DOMAIN-DESIGN-PROCESS-001


# Purpose

This document defines how FlowOS domain architecture should be designed.

FlowOS should use a practical Domain-Driven Design approach inspired by Eric Evans, adapted for modern .NET, modular monolith architecture, SaaS readiness, and event-driven workflows.

The goal is not to implement "pure DDD" mechanically.

The goal is to avoid anemic CRUD design and ensure that code reflects real business behavior.

---

# Core Rule

Do not start with database tables.

Start with:

```text
Language
↓
Business workflows
↓
Bounded contexts
↓
Aggregates
↓
Domain events
↓
Application use cases
↓
Data model
↓
API/UI
```

Database schema is a consequence of the domain model, not the starting point.

---

# Required Design Order

When adding a new product area or module, follow this order:

```text
1. Ubiquitous Language
2. Business Workflows  ← include scenario diagrams (Mermaid)
3. Bounded Context
4. Aggregate Roots     ← include state machine diagrams (Mermaid)
5. Entities and Value Objects
6. Domain Events       ← include event flow diagrams (Mermaid)
7. Application Commands / Queries
8. Data Model
9. API Contracts
10. UI Flows
```

---

# 1. Ubiquitous Language

Before writing code, define the terms used by the business.

Examples:

```text
Client
Lead
Instructor
Class
Booking
Attendance
Membership
Payment
Reward
Achievement
Tenant
Studio
```

Avoid duplicate terms for the same concept.

Bad:

```text
Client
Customer
Member
Participant
User
```

if they all mean the same thing.

If terms are different, document the difference clearly.

Example:

```text
User = authenticated identity
Client = studio customer
Instructor = person teaching classes
Tenant = studio/business using the platform
```

---

# 2. Business Workflows

Describe behavior before data.

Examples:

```text
Client books a class
Client cancels a booking
Instructor marks attendance
Client buys membership
Payment succeeds
Reward is granted
Order is paid
Tenant configures LiqPay
```

Each workflow should describe:

```text
Trigger
Actor
Preconditions
Business rules
State changes
Events emitted
Failure cases
```

---

# 3. Bounded Contexts

FlowOS should use bounded contexts to keep modules clean.

Initial contexts:

```text
Platform / Tenancy
CRM
Scheduling
Booking
Memberships
Attendance
Payments
Notifications
Gamification
Commerce
Integrations
Analytics
```

Rules:

* do not merge unrelated business models
* do not share internal entities between contexts
* communicate through contracts and events
* keep language consistent inside each context

Example:

```text
Payment in Payments context != Order in Commerce context
Membership in Memberships context != Payment in Payments context
```

---

# 4. Aggregate Roots

Aggregate roots protect business invariants.

Examples:

```text
Booking
Membership
ClassSchedule
Order
Tenant
RewardProgram
```

Aggregate design rules:

* aggregates should be small enough to load and modify safely
* aggregate methods should express business behavior
* avoid public setters for important state
* enforce invariants inside aggregate methods
* emit domain events from meaningful state transitions

Example:

```csharp
booking.Cancel(cancelledBy, reason);
membership.UseVisit(classId);
order.MarkAsPaid(paymentId);
```

Avoid:

```csharp
booking.Status = BookingStatus.Cancelled;
membership.RemainingVisits--;
order.IsPaid = true;
```

---

# 5. Entities and Value Objects

Use entities for objects with identity.

Use value objects for concepts defined by value.

Possible value objects:

```text
Money
DateRange
PhoneNumber
EmailAddress
TenantSlug
ColorValue
PaymentReference
```

Do not create value objects for everything automatically.

Use value objects when they improve correctness, validation, or clarity.

---

# 6. Domain Events

Domain events should represent important business facts.

Examples:

```text
ClientCreated
BookingCreated
BookingCancelled
AttendanceMarked
PaymentSucceeded
PaymentFailed
MembershipActivated
MembershipSuspended
RewardGranted
AchievementUnlocked
OrderCreated
OrderPaid
TenantCreated
```

Rules:

* events are facts, use past tense
* events should be immutable
* events should include TenantId when tenant-owned
* events should not expose internal aggregate state unnecessarily
* events should enable cross-module workflows without direct coupling

Good:

```text
BookingCreated
PaymentSucceeded
RewardGranted
```

Bad:

```text
DoBookingStuff
UpdateRewardSystem
CallNotificationService
```

---

# 7. Application Commands and Queries

Use commands for state changes.

Use queries for reads.

Examples:

```text
CreateBookingCommand
CancelBookingCommand
SealActOccurrenceCommand
ActivateMembershipCommand
CreateOrderCommand
PayOrderCommand
```

Queries:

```text
GetScheduleQuery
GetClientBookingsQuery
GetTenantDashboardQuery
SearchClientsQuery
```

Command handlers should:

```text
load aggregate
call aggregate behavior
persist changes
publish events
return Result / Result<T>
```

---

# 8. Error Handling

Expected business failures should use typed errors and `Result<T>`.

Do not throw exceptions for normal business cases.

Examples:

```text
Class is full
Membership expired
Payment already processed
Booking cancellation window expired
Tenant is suspended
```

Use exceptions only for unexpected/system failures.

Errors must be localizable.

Do not return hardcoded user-facing error text from domain logic.

User-facing error messages must support Ukrainian localization (`uk-UA`) by default.

---

# 9. Tenant Awareness

Every tenant-owned concept must include TenantId.

Examples:

```text
Client
Booking
Membership
Payment
Product
Order
Achievement
Reward
Notification
Integration
```

Rules:

* tenant-owned queries must be tenant-scoped
* tenant-owned events must include TenantId
* tenant settings must be tenant-scoped
* tenant integrations must be tenant-scoped
* tests must verify tenant isolation for critical flows

Initial tenancy model:

```text
Shared PostgreSQL database + TenantId isolation
```

Do not implement database-per-tenant unless explicitly requested.

---

# 10. Data Model

Only design database tables after the domain model is clear.

Data model should support domain behavior, not replace it.

Do not create tables just because they seem useful.

Each table should map to:

```text
aggregate
entity
value object persistence
read model
integration state
audit/event state
```

Document important schema choices in:

```text
docs/architecture/data-model.md
```

Persistence implementation and governance details must follow:

```text
docs/architecture/persistence-strategy.md
```

Persistence decisions must remain downstream of:

```text
workflows
aggregates
invariants
commands/queries
events
```

Do not start with database tables, EF Core migrations, CRUD pages, or direct table-style APIs.

---

# 10.1 Auditability by Design

For critical workflows, audit requirements must be captured at design time.

Define:

```text
audited actions
actor
tenant scope
before/after snapshots
trace/correlation id
```

Audit trails for critical events are append-only and access-controlled.

---

# 11. API and UI

API and UI must follow workflows, not expose raw tables.

Good:

```text
POST /bookings
POST /bookings/{id}/cancel
POST /attendance/mark
POST /memberships/{id}/freeze
```

Bad:

```text
PUT /booking-status
PATCH /membership-remaining-visits
```

UI should guide users through business actions, not database editing.

---

# 12. Practical DDD Rules

Use DDD where it provides clarity.

Avoid mechanical overengineering.

Do not create:

```text
Repository for every entity
Factory for every entity
Value object for every primitive
Domain service for every method
Interface for every class
```

unless there is a clear reason.

Prefer:

```text
clear aggregate behavior
small modules
explicit commands
typed errors
domain events
tenant-aware models
tests around invariants
```

---

# 12.1 Internal Credits Domain Rule

If internal credits/value-unit is used, model it explicitly as a separate domain concept.

Do not mix:

```text
external money payment states
internal credits/wallet accounting
```

---

# 13. First Vertical Slice

The first implementation slice should validate the architecture:

```text
Tenant
↓
Client
↓
Class / Schedule
↓
Booking
↓
Attendance
↓
Membership usage
↓
Notification
```

Do not start with the complete platform.

Use this slice to prove:

```text
tenant isolation
module boundaries
commands/queries
events
error handling
Blazor UI
EF Core persistence
tests
```

---

# 14. Agent Workflow

When an agent receives a task for a new module or major feature, it must:

```text
1. Read AGENTS.md
2. Read docs/architecture/stack.md
3. Read docs/architecture/domain-design-process.md
4. Inspect existing modules
5. Identify bounded context
6. Define or update terms
7. Define workflow
8. Identify aggregate root
9. Identify events
10. Only then implement code
```

For non-trivial domain work, an agent should first propose:

```text
- context
- aggregate
- command/query
- events
- errors
- tenant rules
- tests
```

before writing implementation.

---

# 15. Output Expected From an Agent

For domain design tasks, an agent should summarize:

```text
Bounded context:
Aggregate root:
Entities:
Value objects:
Commands:
Queries:
Events:
Errors:
Tenant rules:
Persistence impact:
Tests:
Open questions:
```

---

# 16. Blueprint Visualization Requirements

Every domain blueprint (`docs/architecture/domain/*.md`) must include visual diagrams.
Diagrams are not optional — a blueprint without diagrams is incomplete.

See `docs/adr/0006-scenario-and-blueprint-visualization-strategy.md` for the full
tooling decision. Summary:

## Mermaid — required in every blueprint

Embed diagrams directly in the `.md` file using fenced code blocks:

````text
```mermaid
sequenceDiagram
    actor Student
    participant Booking
    ...
```
````

### Required diagrams per blueprint

| Blueprint element | Required diagram type |
|---|---|
| Primary scenario (actor interaction) | `sequenceDiagram` |
| Aggregate with non-trivial lifecycle | `stateDiagram-v2` |
| Cross-context event flow | `sequenceDiagram` with context labels |
| Decision / policy flow | `flowchart TD` |

At minimum, every blueprint must include a `sequenceDiagram` for the happy path
and a `stateDiagram-v2` for each aggregate with more than two states.

### Example — aggregate state machine

```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> Active : Activate
    Active --> Suspended : Suspend
    Active --> Archived : Archive
    Suspended --> Active : Reactivate
    Suspended --> Archived : Archive
    Archived --> [*]
```

### Example — scenario sequence

```mermaid
sequenceDiagram
    actor Practitioner
    participant Scheduling
    participant Booking
    participant Notifications

    Practitioner->>Scheduling: PublishSession
    Scheduling-->>Booking: SessionPublished
    Booking->>Booking: OpenForBooking
    Booking-->>Notifications: BookingOpened
```

## Derived Mermaid diagrams — for structural / C4-style diagrams

Use `flowos diagram generate` for system-level structural diagrams: one domain
class diagram per module (`.tmp/flowos/diagrams/modules/<Module>.mmd` —
aggregates, value objects, inheritance, events raised) and one cross-module
dependency graph (`.tmp/flowos/diagrams/module-dependency-graph.mmd`, derived
from real `.csproj` `ProjectReference` edges). Both render as Mermaid and are
generated from the code, not hand-authored. `flowos issue get <N>` injects the
relevant module diagram automatically for the issue's `domain:*` label.

This supersedes the Structurizr-DSL plan of ADR-0006 — see
[ADR-0018](../adr/0018-derived-mermaid-diagrams-supersede-structurizr-dsl.md).
No `.dsl` files or Structurizr Lite container exist in this repo. Structurizr
is **not** used here for structural or scenario/workflow diagrams.

## FigJam — for discovery workshops only

EventStorming, actor journey mapping, and scenario brainstorming sessions may use
FigJam. FigJam output feeds blueprint authoring; it is not the durable artefact.

---

# Forbidden

Do not:

```text
start with EF Core migration
start with CRUD pages
expose database tables directly as API
put business rules in Blazor components
hardcode localized error text in domain
skip TenantId for tenant-owned data
directly couple unrelated modules
introduce microservices
introduce ABP
```

---

# Summary

FlowOS should use pragmatic DDD.

The goal is:

```text
business behavior first
database second
UI/API third
```

The architecture should remain simple, modular, tenant-aware, event-driven, and ready for SaaS evolution.
