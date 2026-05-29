# Feature Flags

Use `Microsoft.FeatureManagement`.

## Flag Scopes

- per-tenant feature toggles
- beta feature rollout
- SaaS plan-based feature access
- emergency kill switches

## Rollout Strategy

- dark launch
- internal enablement
- limited tenant rollout
- broader rollout after telemetry validation

## Kill Switch Strategy

- immediate disable path for unstable capabilities
- documented owner and rollback procedure per critical flag

## SaaS Plan Features

Examples:
- Shop
- Gamification
- AI Assistant
- Advanced Analytics
- Integrations

## Rules

- feature flags do not replace authorization
- tenant context required for tenant-scoped flags
- flag state changes should be auditable
