# Eventing Architecture

Trace ID: TRC-EVENTING-001


## Purpose

FlowOS uses event-driven communication between modules to preserve strict modular boundaries inside a modular monolith while still enabling end-to-end workflows.

This approach supports:

- low coupling between bounded contexts
- explicit business facts as integration surface
- tenant-safe cross-module behavior
- resilient internal workflows with retries and isolation
- SaaS-ready evolution without introducing microservices

Eventing in FlowOS is internal-first and modular-monolith-first. It does not assume a distributed service mesh or an external broker in the initial architecture.

## Canonical Baseline Policy (Issue #31)

This document is the canonical eventing baseline for FlowOS modular monolith delivery.

Policy intent:
- keep module boundaries strict while enabling cross-module workflows
- separate command intent from event facts
- separate domain facts from integration contracts
- enforce tenant-safe event propagation by default
- define reliability and metadata requirements before broad implementation

Related follow-up tasks:
- `#100` outbox/inbox and cross-module reliability strategy
- first-slice implementation issues (`#23`, `#24`, `#25`, `#26`) consume this baseline

## Event Types

### Domain Events

Domain events represent business facts that already happened inside a bounded context.

Examples:

- `BookingCreated`
- `BookingCancelled`
- `MembershipActivated`
- `AttendanceMarked`
- `PaymentSucceeded`

Rules:

- immutable
- past tense naming
- business facts only
- emitted by aggregates
- contain `TenantId` when tenant-owned

Domain events are raised by aggregate behavior and become the canonical way to trigger reactions in other modules without direct domain coupling.

### Integration Events

Integration events are contracts used for module-to-module workflows and external-facing integration boundaries.

Primary purposes:

- external integrations
- notifications
- cross-module reactions
- read-model projections

Examples:

- `NotificationRequested`
- `ExternalLeadReceived`
- `PaymentWebhookReceived`

Difference from domain events:

- Domain events capture internal business facts from aggregates.
- Integration events are workflow-facing contracts used to coordinate reactions across module/application boundaries and external systems.

In FlowOS, a domain event may lead to one or more integration events, but they are not interchangeable by default.

## Commands vs Events

Commands:

- request an action
- have a single handler
- represent intent to change state

Examples:

- `CreateBookingCommand`
- `CancelBookingCommand`
- `MarkAttendanceCommand`

Events:

- describe a fact that already happened
- can have multiple consumers
- are not imperative requests

Commands are directional and owned by the target module. Events are observational and allow decoupled reactions.

Boundary rule:
- commands MUST NOT be represented as events
- events MUST NOT be used as imperative remote procedure calls

## Wolverine Usage

Wolverine is the canonical application messaging mechanism in FlowOS for command handling and event-driven workflows.

Baseline usage:

- command handlers execute state-changing use cases
- event handlers react to domain/integration events
- durable messaging is used when reliability requirements justify persistence/retry guarantees
- transactional boundaries keep aggregate state changes and event publication consistent

Implementation expectations:

- handler logic stays in application layer, not UI/controllers
- business invariants remain in aggregates
- cross-module behavior is triggered through events/contracts
- handlers are tenant-aware and idempotent

Example flow:

`CreateBookingCommand`
-> Booking aggregate
-> `BookingCreated`
-> `NotificationRequested`
-> read-model / KPI projection update

This flow demonstrates domain fact emission, contract-based cross-module reaction, and read-model updates without direct aggregate sharing.

Outbox/inbox implementation details are documented separately in `docs/architecture/integration-guidelines.md` and expanded in a dedicated follow-up design document when the first durable cross-module flows are implemented.

## Cross-Module Communication Rules

Required rules:

- no direct module domain references
- prefer events/contracts
- modules own their data
- handlers may react but not mutate foreign aggregates directly

Guidance:

- a consuming module may issue its own command/behavior based on an event
- a consumer must not bypass owner-module invariants
- shared primitives belong in `BuildingBlocks`, not in another module's domain model

Examples:

- Booking -> Notifications (`BookingCreated` -> `NotificationRequested`)
- Booking -> read models (`BookingCreated` projected into tenant KPI read models — a projection concern, not a bounded module)
- Attendance -> Gamification (`AttendanceMarked` contributes progress)
- Payments -> Memberships (`PaymentSucceeded` enables membership activation/use)

## Reliability

### Idempotency

Handlers must be safe to retry.

Requirements:

- handler side effects are idempotent where duplicates are possible
- payment and webhook processing must be idempotent
- duplicate event delivery must not corrupt state

Typical safeguards:

- deduplication keys/message IDs
- idempotent upsert/projection patterns
- state transition guards (ignore already-applied transitions)

### Retry Policy

FlowOS uses retry behavior for transient failures in message handling.

Policy baseline:

- transient errors are retried automatically
- platform-level retry defaults are defined centrally
- each module may override retry behavior for its own handlers where business risk or side effects require it
- non-transient failures should surface to dead-letter handling for inspection and recovery

Dead-letter handling concept:

- failed messages that exceed retry policy are quarantined
- operational workflows inspect, correct root cause, and replay when safe
- audit and correlation data must be preserved

### Failure Isolation

A failing consumer must not break unrelated processing.

Requirements:

- independent handlers process independently
- one handler failure should not invalidate already-successful handlers
- operational visibility must allow per-handler diagnosis

This preserves resilience in modular workflows and prevents cascading failures across bounded contexts.

## Tenant Awareness

Tenant safety is mandatory for eventing.

Requirements:

- tenant-owned events include `TenantId`
- handlers validate tenant context
- background processing preserves tenant context

Examples:

- `BookingCreated` contains `TenantId` and is handled only within matching tenant scope
- webhook-derived events map to tenant integration configuration before state mutation
- scheduled or retried processing rehydrates original tenant context before executing handler logic

Tenant context must never be inferred from unsafe defaults when processing tenant-owned events.

## Event Metadata (Minimum Required)

All event contracts must include the minimal required metadata:

- `EventId` (unique message/event identifier for deduplication and traceability)
- `OccurredAtUtc` (fact timestamp in UTC)
- `TenantId` (required for tenant-owned events)
- `CorrelationId` (cross-handler/request trace linkage)
- `EventType` (stable contract/event name)

Optional metadata such as `CausationId`, `SchemaVersion`, and `SourceModule` should be added when needed by workflow complexity, diagnostics, or contract evolution.

## Event Versioning

Initial strategy:

- additive evolution preferred
- avoid breaking existing consumers
- version only when necessary

Rules:

- preserve backward compatibility for existing contracts whenever possible
- add optional fields before introducing breaking shape changes
- if breaking change is unavoidable, introduce explicit new version/event contract and migration window

Versioning discipline is required because event contracts are module integration surfaces.

## Event Catalog (Initial)

### Platform

- `TenantCreated`
- `TenantActivated`
- `TenantSuspended`

### CRM

- `LeadCreated`
- `LeadConverted`
- `ClientCreated`

### Scheduling

- `ScheduleCreated`
- `ScheduleUpdated`

### Booking

- `BookingCreated`
- `BookingConfirmed`
- `BookingCancelled`

### Attendance

- `AttendanceMarked`
- `NoShowRecorded`

### Memberships

- `MembershipActivated`
- `MembershipExpired`
- `VisitConsumed`

### Payments

- `PaymentCreated`
- `PaymentSucceeded`
- `PaymentFailed`
- `PaymentRefunded`

### Notifications

- `NotificationRequested`
- `NotificationSent`
- `NotificationFailed`

### Gamification

- `AchievementUnlocked`
- `RewardGranted`

### Shop

- `ProductCreated`
- `OrderPlaced`
- `OrderCancelled`

### Integrations

- `ExternalProviderConnected`
- `ExternalProviderDisconnected`
- `ExternalCredentialStored`
- `ExternalCredentialRotated`
- `ExternalCredentialRevoked`
- `ExternalTokenRefreshed`
- `ExternalProviderAuthFailed`
- `ExternalLeadReceived`
- `IntegrationWebhookReceived`
- `IntegrationWebhookFailed`
- `IntegrationSyncCompleted`
- `IntegrationSyncFailed`
- `IntegrationSettingsUpdated`
- `TenantIntegrationViewed`
- `TenantIntegrationDisabled`

### Practitioner

- `PractitionerProfileCreated`
- `PractitionerProfileActivated`
- `HostFacetActivated`
- `DisciplineRemoved`

### Relationships

- `StudentProfileProvisioned`
- `StudentEdgeEstablished`
- `TeacherEdgeEstablished`

### LearningPaths

- `LearningPathPublished`
- `StudentEnrolled`
- `EnrollmentWithdrawn`

### ContentHub

- `ContentPagePublished`
- `ContentPageArchived`
- `PlatformContentPagePublished`

### Telegram

- none (channel adapter; delivery, not an event source)

## First Vertical Slice Event Chain (Reference)

Reference chain:

```text
Tenant -> Client -> Schedule Slot -> Booking -> Attendance -> Membership Usage -> Notification Request
```

Minimal first-slice event chain:
- `TenantActivated` (tenant operational gate)
- `ClientCreated`
- `BookingCreated`
- `BookingConfirmed`
- `AttendanceMarked`
- `VisitConsumed`
- `NotificationRequested`
- `NotificationSent` / `NotificationFailed`

Purpose:
- provide the smallest meaningful chain that validates modular event boundaries and tenant-safe propagation before broader domain expansion

## Testing Expectations

Event-driven flows must include tests for:

- aggregate emits correct event
- handler reacts correctly
- tenant isolation
- idempotency
- retry behavior

Testing expectations align with modular ownership and tenant-safety quality gates.

## Non-Goals

This baseline explicitly does not assume:

- microservices
- distributed event bus requirement
- event sourcing requirement
- external broker requirement for initial architecture

Specifically, this baseline does not introduce Kafka, RabbitMQ, Azure Service Bus, NServiceBus, MassTransit, or service-distributed topology assumptions.

## Issue #31 Definition-of-Done Mapping

- Domain vs integration event model defined:
  - `Event Types` section
  - `docs/domain/events.md` classification fields
- Commands vs events boundaries defined:
  - `Commands vs Events` section
- Wolverine usage baseline defined:
  - `Wolverine Usage` section
- Reliability expectations defined:
  - `Reliability` section (idempotency, retry, failure isolation)
- Tenant-awareness and required event metadata defined:
  - `Tenant Awareness` and `Event Metadata (Minimum Required)` sections
- Initial event catalog documented:
  - `Event Catalog (Initial)` section
