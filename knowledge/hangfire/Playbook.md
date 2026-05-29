# Hangfire Playbook (FlowOS)

## Core use cases
- Class reminders
- Membership expiration checks
- Payment reconciliation jobs
- Waitlist promotion

## Job design rules
- Idempotent handlers only.
- Explicit retries and backoff.
- Timeout and cancellation support.
- Structured logs with correlation + tenant context.

## Operational baseline
- Separate queues by concern (`critical`, `default`, `low`).
- Protect dashboard with admin-only authorization.
- Alert on repeated failures and dead-letter-like patterns.

## Anti-patterns
- Putting core transactional source-of-truth only in jobs.
- Fire-and-forget jobs without observability.
