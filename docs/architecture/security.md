# Security

Trace ID: TRC-SEC-ARCH-001

## Authentication Model

- ASP.NET Core Identity + OpenIddict
- Local credentials + social providers

## Authorization Model

Two orthogonal dimensions — see `authorization-model.md` (TRC-AUTHZ-001) for the full model:

Platform authorization roles (infra rights, no trust):
- PlatformOwner
- PlatformAdmin
- BillingAdmin
- SupportAdmin

Facet identity (trust-bearing, self-activated, not an authorization grant — a person may
hold several at once):
- Student
- Teacher (`Practitioner`)
- Host

There are no tenant-scoped authorization roles. The legacy "Studio roles" (StudioOwner,
StudioAdmin, Instructor, Receptionist, Client) are dissolved.

## Tenant Isolation

- `TenantId` required for tenant-owned data
- tenant-scoped reads/writes by default
- explicit elevation path for cross-tenant operations

## Webhook and Payment Security

- Verify signatures before state changes
- Idempotent webhook handling
- Reconciliation for uncertain states

## Secret Management

- no secrets in source code
- environment/secret store managed configuration
- key rotation policy

## Audit Requirements

- append-only audit trails
- actor, action, tenant, before/after, correlation id
- controlled access by role and scope

## Rate Limiting and Cloudflare

- protect auth, booking, payment, webhook routes
- WAF + bot protection + TLS strict mode

## Attack Surfaces

- auth endpoints
- webhooks
- admin operations
- integration credentials

## Trust Boundaries

- public edge (Cloudflare)
- application boundary
- data boundary (PostgreSQL)
- external integration boundary

## Security-Sensitive Operations

- role changes
- payment/refund transitions
- integration configuration changes
- tenant suspension/activation
