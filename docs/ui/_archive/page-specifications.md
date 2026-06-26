# Page Specifications Blueprint

Trace IDs: TRC-UI-BLUEPRINT-001
Related: #320

## Purpose

Define the initial page inventory and the required behavior fields for future Web UI implementation tasks.

Each future page spec must include:
- route
- persona and role
- purpose
- tenant scope
- permissions
- data dependencies
- primary actions
- loading, empty, error, forbidden, and success states
- responsive notes
- follow-up implementation tasks

## Public and Auth Pages

| Page | Route | Purpose | Key states |
|---|---|---|---|
| Sign in | `/account/sign-in` | Authenticate user and restore return URL. | initial, submitting, invalid credentials, expired session, tenant selection required |
| Sign out | `/account/sign-out` | End session and clear tenant-scoped client state. | confirming, signed out |
| Access denied | `/account/forbidden` | Explain missing permission without leaking resource data. | forbidden, support/contact action |
| Tenant unavailable | `/account/tenant-unavailable` | Explain suspended/inactive tenant state. | suspended, setup incomplete, support contact |
| Public landing | `/` or tenant host | Present tenant-branded studio public entry. | loading public tenant, public content unavailable, lead capture success |
| Public booking | `/book` | Start booking from public context. See `docs/ui/booking-flow-waitlist-availability.md`. | slot available, slot full, waitlist open, slot selected, auth required, membership required, payment required |

## Application Shell

| Element | Behavior |
|---|---|
| Header | Shows active tenant, user menu, notifications, and account actions. |
| Sidebar | Shows role/permission-filtered tenant or platform navigation. |
| Breadcrumbs | Required for nested admin details and resource pages. |
| Tenant selector | Visible only for users with multiple tenant memberships. |
| User menu | Shows current user identity, profile, security, sign out. |

## Tenant Workspace Pages

| Page group | Route group | Primary roles | Data dependencies | Primary actions |
|---|---|---|---|---|
| Dashboard | `/admin/dashboard` | StudioOwner, StudioAdmin | tenant summary, today schedule, payment exceptions, lead counts | review, navigate to exception queues |
| Scheduling/bookings | `/admin/schedule`, `/admin/bookings` | StudioAdmin, Receptionist, Instructor | slots, classes, bookings, instructor assignment, availability, waitlist queue | create/update session, book, cancel, waitlist |
| Clients/CRM | `/admin/crm/*` | StudioAdmin, Receptionist | leads, clients, contact consent, source attribution | create lead/client, qualify, convert |
| Attendance | `/admin/attendance` | Instructor, Receptionist, StudioAdmin | sessions, expected participants, attendance records | mark present/no-show, request correction |
| Memberships/payments | `/admin/memberships`, `/admin/payments` | StudioOwner, StudioAdmin, Receptionist | membership offers, client memberships, payment status | sell/renew, retry payment, review exceptions |
| Products/shop | `/admin/products`, `/admin/orders` | StudioOwner, StudioAdmin, Receptionist | products, orders, inventory status | manage products, fulfill orders |
| Notifications | `/admin/notifications` | StudioOwner, StudioAdmin, Receptionist | templates, delivery status, recipient policy | send operational notification, review failures |

## Client Workspace Pages

| Page | Route | Purpose | Primary actions |
|---|---|---|---|
| Client overview | `/app` | Show next booking, membership status, payment prompts, rewards, notifications. | book class, renew membership, view booking |
| Bookings | `/app/bookings` | List own bookings, upcoming classes, and active waitlist entries. See `docs/ui/booking-flow-waitlist-availability.md`. | view, cancel, join/leave waitlist, reschedule where allowed |
| Memberships | `/app/memberships` | Show active/expired memberships and visits. | renew, buy, view usage |
| Payments | `/app/payments` | Show own payment history and pending payment links. | retry payment, view receipt |
| Rewards | `/app/rewards`, `/app/achievements` | Show engagement progress. | view reward detail |
| Orders | `/app/orders` | Show own shop orders. | view status |
| Notifications | `/app/notifications` | Show reminders and messages. | mark read, open action link |

## Platform Admin Pages

| Page | Route | Purpose | Rules |
|---|---|---|---|
| Platform dashboard | `/platform` | Cross-tenant operational overview. | global scope only |
| Tenant list | `/platform/tenants` | Find tenant and onboarding/support state. | audited access |
| Tenant details | `/platform/tenants/{tenantId}` | Support tenant setup/status. | no tenant business mutation by default |
| Tenant suspend/activate | tenant details action | Execute privileged platform action. | confirmation and audit required |
| Admin audit log | `/platform/audit` | Review privileged actions. | no PII overexposure |
| Health/governance | `/platform/health`, `/platform/governance` | Internal diagnostics and project health. | operational projection only |

## Required Page States

Every implemented page must define:
- initial loading
- background refresh
- empty data
- partial failure
- validation failure
- unauthorized `401`
- forbidden `403`
- tenant missing/suspended
- mutation pending
- mutation success
- mutation failure
