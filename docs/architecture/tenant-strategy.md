# Tenant Strategy

Trace ID: TRC-TENANT-STRATEGY-001

## TenantId Strategy

- `TenantId` is mandatory for tenant-owned domain data.
- Tenant context must be resolved per request/job/event.

## Shared Database Model

- Single PostgreSQL database with logical isolation by `TenantId`.
- No database-per-tenant in initial architecture.

## Tenant Ownership Rules

- Client, Booking, Membership, Payment, Product, Order, Reward, Integration, Notification are tenant-owned.
- Platform-level entities remain separate from tenant-owned entities.

## Tenant Settings

- Tenant-scoped configuration with explicit categories: branding, localization, integrations, feature flags.

## Tenant Branding

- Brand name/theme/assets configurable per tenant.
- Product name not hardcoded deeply.

## Tenant Integrations

- Credentials and mapping rules scoped per tenant.
- Integration failures must not leak cross-tenant data.

## Tenant Permissions

- Platform roles separated from tenant roles.
- Elevated cross-tenant operations are explicit, audited, and limited.

## Tenant-Aware Events

- Tenant-owned events include `TenantId`.
- Consumers must validate tenant context before processing.

## Tenant-Aware Jobs

- Background jobs execute with explicit `TenantId` context.
- Retry/idempotency must preserve tenant safety.

## Future Evolution Path

- Keep abstraction boundaries ready for optional enterprise isolation models later.
- Continue with shared DB + strict tenancy until explicit product decision.
