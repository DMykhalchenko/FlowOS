# Audit System Requirements

Trace ID: TRC-SEC-AUDIT-001


## Purpose

Define mandatory requirements for a production-grade audit system in FlowOS.

## Core Requirement

FlowOS must include an auditable event trail for security-sensitive and business-critical actions.

## Mandatory Audit Scope

- authentication and authorization changes
- role and permission changes
- booking and attendance changes
- membership lifecycle changes
- payment state transitions
- integration and settings changes
- tenant configuration changes

## Audit Record Contract

Each audit entry should contain:

- event id
- timestamp (UTC)
- actor (user/system/service)
- tenant id (if applicable)
- action type
- target entity and identifier
- before state (where applicable)
- after state (where applicable)
- trace/correlation id

## Integrity and Access Rules

- audit records are append-only
- direct destructive edits to audit history are prohibited
- read access is restricted by role and tenant scope
- platform-level access to cross-tenant audit data requires explicit elevated permission

## Retention and Compliance

- retention policy must be defined and enforced
- GDPR requirements must be respected for personal data handling in audit payloads
- sensitive fields should be masked or minimized in audit snapshots

## Integration Lifecycle Audit Requirements

All external provider integration events must produce audit records. This section extends the mandatory audit scope for the integrations domain.

### Audited integration events

| Action | Audit trigger | Required fields |
|---|---|---|
| Provider connected | `ExternalProviderConnected` | TenantId, Provider, actor, timestamp, scopes requested |
| Provider disconnected | `ExternalProviderDisconnected` | TenantId, Provider, actor, reason, timestamp |
| Token refreshed | `ExternalTokenRefreshed` | TenantId, Provider, timestamp (no token value) |
| Token refresh failed | `ExternalProviderAuthFailed` | TenantId, Provider, error code, timestamp |
| Webhook received | `IntegrationWebhookReceived` | TenantId, Provider, idempotency key, timestamp |
| Webhook processing failed | `IntegrationWebhookFailed` | TenantId, Provider, idempotency key, error summary, timestamp |
| Integration settings changed | `IntegrationSettingsUpdated` | TenantId, Provider, changed fields (no credentials), actor, timestamp |

### Credential audit rules

- Provider tokens (access, refresh, id) must **never** appear in audit records — replace with `[REDACTED]`.
- The `ConnectExternalProvider` audit entry records which OAuth scopes were granted, not the tokens themselves.
- Credential rotation events are audited by timestamp and actor only.

### Cross-tenant integration audit

- Platform-level audit access (viewing audit records across tenants) requires an explicit elevated permission and is itself audited.
- Tenant admins can view integration audit records for their own tenant only.

## Operational Requirements

- audit writes should be resilient and not silently dropped
- failed audit persistence must trigger alerting
- critical audit events should be searchable for incident response

