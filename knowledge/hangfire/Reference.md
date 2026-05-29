# Hangfire Reference (Offline Snapshot for FlowOS)

## Scope in FlowOS
- Internal background jobs and recurring automation.
- Not a source-of-truth for domain invariants.

## Recommended queue model
- `critical`: payment reconciliation, urgent reminders
- `default`: standard jobs
- `low`: non-critical housekeeping

## Reliability checklist
- idempotent job handlers
- explicit retries/backoff
- bounded timeouts
- cancellation handling
- dead/failing job monitoring and alerting

## Security and access
- dashboard behind strict admin auth
- restrict dashboard exposure/network path
- avoid leaking sensitive payload data in job arguments/logs

## Common FlowOS jobs
- class reminders (T-24h, T-2h)
- membership expiration notifications
- payment status sync/reconciliation
- waitlist promotion

## Testing checklist
- handler idempotency under retry
- failure retry policy behavior
- queue routing by job criticality
- observability fields present (tenant, correlation)

## Key references
- Root: https://docs.hangfire.io/en/latest/
- Background methods: https://docs.hangfire.io/en/latest/background-methods/index.html
- Processing internals: https://docs.hangfire.io/en/latest/background-processing/index.html
