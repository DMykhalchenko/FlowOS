# Event Patterns

Trace ID: TRC-PATTERN-EVENTS-001

## Purpose

Define how modules in FlowOS communicate without tight coupling.

## Core Rules

- use domain/integration events for cross-module reactions
- do not call unrelated module internals from core domain logic
- include tenant context in events where data is tenant-owned
- design handlers to be idempotent where retries are possible

## Event Contract Pattern

Events should contain:

- event id
- occurred at UTC timestamp
- tenant id (when applicable)
- aggregate/business identifiers
- minimal payload required for downstream handlers

## Flow Pattern

```text
Module A action
  -> Domain event
  -> Integration event publication
  -> Module B/C handlers react
```

Reminder/engagement example:

```text
BookingCreated
  -> ReminderRequested (T-24h, T-2h)
  -> NotificationSent
```

## Reliability Pattern

- prefer durable messaging for critical workflows
- add retry strategy with dead-letter handling for poison messages
- ensure handler side effects are safe under at-least-once delivery
