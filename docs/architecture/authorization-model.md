# Authorization Model

Trace ID: TRC-AUTHZ-001

## Role Sets

Platform roles:
- PlatformOwner
- PlatformAdmin
- BillingAdmin
- SupportAdmin

Studio roles:
- StudioOwner
- StudioAdmin
- Instructor
- Receptionist
- Client

## Scope Model

- Platform scope: cross-tenant operations (strictly limited + audited).
- Tenant scope: studio-owned operations constrained by `TenantId`.
- Ownership scope: actor can access only own resources where applicable.

## Policy Examples

- Instructor: view/manage own classes and attendance only.
- Receptionist: manage bookings/clients/payments for tenant, no platform billing.
- Client: view/manage own bookings, memberships, payments, orders.
- StudioAdmin: manage studio settings and tenant-local operations.
- PlatformAdmin: tenant support tools with mandatory audit trail.

## Permission Naming Convention

`<context>.<resource>.<action>`

Examples:
- `booking.booking.create`
- `attendance.record.mark`
- `payments.payment.refund`
- `platform.tenant.suspend`

## Audit for Privileged Actions

Required for:
- cross-tenant access
- role/permission changes
- payment/refund operations
- integration/security configuration changes
