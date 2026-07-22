# ADR-0003: Use Wolverine for Application Messaging

- Status: Superseded by [ADR-0015](0015-domain-events-as-the-feed-backbone.md)
- Date: 2026-05-29
- Superseded: 2026-07-22
- Trace ID: TRC-ADR-0003

> **Superseded.** Wolverine was never adopted — there are **zero** references to
> it in `src/`. The event-delivery mechanism this ADR anticipated is instead the
> **transactional outbox** decided in
> [ADR-0015](0015-domain-events-as-the-feed-backbone.md) (`DomainEventOutboxInterceptor`
> → `OutboxDrainWorker` → `IOutboxEventHandler`), and command handling is direct
> pragmatic-CQRS application handlers. This record is kept for decision history;
> do not treat its decision as in force. See ADR-0015 for the as-built model.

## Context

FlowOS requires command handling and event-driven workflows across modules while preserving modular boundaries and tenant safety.
The platform also needs reliable background processing with retries and scheduling support.
Architecture guidance already positions Wolverine as the preferred messaging/workflow mechanism and Hangfire for scheduled jobs.

## Decision

Use Wolverine for application messaging, command handling, and domain/event workflows where appropriate.

Operational model:

- Commands are the primary mechanism for state-changing use cases.
- Events are immutable business facts (past tense, tenant-aware where tenant-owned).
- Cross-module communication uses events and contracts, not direct module internals.
- Background/event processing must be idempotent and support retry policies.
- Hangfire remains the mechanism for recurring and delayed scheduled jobs.

## Considered Options

- Wolverine + Hangfire split responsibilities (selected)
- In-process direct calls between modules (rejected)
- Hangfire-only for all workflows (rejected)

## Consequences

Positive:

- Clear separation between command handling, event workflows, and scheduler concerns.
- Better decoupling between modules through contracts/events.
- Improved resilience through retries and idempotent processing expectations.

Trade-offs:

- Requires consistent handler conventions and idempotency design discipline.
- Event contract changes must be managed carefully to avoid breaking consumers.

## Rollback / Revisit Criteria

Revisit when:

- messaging throughput/reliability requirements are not met,
- operational complexity materially exceeds value,
- or a better-aligned messaging architecture is justified by measured production constraints.

Any replacement or major change in messaging approach requires a new ADR with migration and compatibility plan.

## Related Documents

- `AGENTS.md`
- `docs/architecture/stack.md`
- `docs/architecture/module-boundaries.md`
- `docs/architecture/domain-design-process.md`
- `docs/architecture/tenant-strategy.md`
