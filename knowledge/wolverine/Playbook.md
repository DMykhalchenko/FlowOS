# Wolverine Playbook (FlowOS)

## Role
Mediator + messaging runtime for modular monolith workflows.

## Recommended usage
- Commands/queries in module application layer.
- Domain/integration events for module-to-module reactions.
- Durable processing for critical async flows.

## Patterns
- Idempotent handlers
- Retry-safe side effects
- Explicit event contracts with tenant context

## Typical flow
`BookingCreated -> ReminderRequested -> NotificationSent`

## Anti-pattern
Directly invoking unrelated module internals from core domain logic.
