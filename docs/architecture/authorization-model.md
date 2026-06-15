# Authorization Model

Trace ID: TRC-AUTHZ-001

## Two Orthogonal Dimensions (DISC-011 / INV-AUTH-001)

Identity and authorization are separate dimensions and must never be conflated
(INV-AUTH-001: role assignments must respect platform-role vs tenant-role separation).

### Dimension 1 — Facet Identity (trust-bearing, no infra rights)

Actors on the platform carry one or more identity facets. Facets are activated, not
assigned. They bear trust (Довіра) and determine which product surfaces an actor
engages with. They are NOT authorization grants.

| Facet | Code term | Nature | Activates when |
|---|---|---|---|
| **Student** | `Student` | Attends organised sessions; earns trust through presence and consistency | Actor makes a first booking attempt |
| **Teacher** | `Practitioner` | Leads practice; earns trust through session delivery and peer collaboration | Actor publishes a practice profile |
| **Host** | `Host` | Takes responsibility for the people at an organised event, holding the right to do so | Actor opens a space or studio for organised activity |

A single person may hold multiple facets simultaneously (e.g. a teacher who also operates
their own studio activates both the Teacher facet and the Host facet; trust flows
independently on each).

#### Host-facet representation (not a facet; not an authz role)

A Host may use **host staff** — physical representations of the Host — to perform
operational tasks (e.g. managing bookings, recording presence). Host staff:
- Are NOT actors on the platform, NOT a facet, NOT an authorization role.
- Need not be users of the product; they operate as agents of the Host.
- Perform **only the Host's part** of any act (e.g., the presence key); they add no
  independent confirmation and cannot witness for Teacher or Student sides.
- Bear no personal trust responsibility; the act and its trust responsibility remain
  the Host's. A Host cannot fabricate presence by directing staff — the other real
  participants (Teacher, Student) are always required.

Tenant self-configuration (studio settings, notifications) is a mode within the Host
facet; it is not a separate studio admin role.

### Dimension 2 — Platform Authorization Roles (infra rights, no trust)

Platform roles grant cross-tenant or platform-scoped operational rights. These are the
only formal authorization grants in the system. They carry no trust implications.

| Platform role | Scope |
|---|---|
| PlatformOwner | Full platform access |
| PlatformAdmin | Tenant support tools (cross-tenant, mandatory audit) |
| BillingAdmin | Platform billing and subscription management |
| SupportAdmin | Support diagnostics and tenant assistance |

There are no tenant-scoped authorization roles. The legacy "Studio roles"
(StudioOwner, StudioAdmin, Instructor, Receptionist, Client) are dissolved — they
are replaced by the facet model above and have no authorization significance.

## Scope Model

- Platform scope: cross-tenant operations; requires a platform authorization role; strictly limited + audited.
- Tenant scope: studio-owned operations constrained by `TenantId`; accessible to the active Host facet.
- Ownership scope: actor can access only own resources where applicable (Student sees own bookings; Teacher sees own sessions).

## Policy Examples

- Teacher facet: view and manage own sessions and attendance only.
- Host facet: manage studio settings and all tenant-local operations; no platform billing.
- Host staff (host representative): manages bookings/attendance/payments on behalf of the Host; no platform billing access.
- Student facet: view and manage own bookings, memberships, payments, orders.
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
