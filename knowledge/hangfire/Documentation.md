# Hangfire for FlowOS

## Role
Reliable internal background jobs (not core source of truth).

## Use cases
- class reminders
- membership expiration checks
- payment reconciliation/sync
- waitlist promotion

## Rules
- Jobs must be idempotent.
- Define retries/timeouts explicitly.
- Secure dashboard access (admin-only).
- Track failures with alerts.

## Official docs
- https://docs.hangfire.io/en/latest/
- https://docs.hangfire.io/en/latest/background-methods/index.html
