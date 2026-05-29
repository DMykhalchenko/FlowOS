# Extensibility

## Strategy

Use provider-based extensibility where variability is expected.

## Extensible Areas

- payment providers (LiqPay now; WayForPay/Monobank/Stripe later)
- notification channels (Telegram/Email/Messenger now; Viber/SMS/Push later)
- storage providers (Local now; R2/S3 later)
- social/integration providers (Meta/Google/Telegram)
- automation providers (Hangfire + n8n)
- AI providers (future)

## Principles

- Interface abstraction only where change is expected.
- No generic plugin marketplace system in MVP.
- Tenant-scoped provider settings.
- Capability flags for optional features.
- Contract tests mandatory for provider boundaries.

## Anti-Pattern

- Over-engineered plugin framework before real variability pressure.
