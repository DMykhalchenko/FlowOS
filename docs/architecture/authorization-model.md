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

#### Internal accounts — an actor that is not a person (#5423)

Everything above assumes an actor is a person; `IPlatformOwned` states it outright ("a
`PlatformActorId` is, per ADR-0016, a PERSON"). The platform also operates accounts of its own —
an E2E test harness, an operator login, the mailbox behind a public address — and those accounts
sign in, complete onboarding and acquire ordinary `StudentProfile` and `PractitionerProfile` rows
like anyone else. Until #5423 nothing recorded the difference, so every surface that lists people
listed them: on production 2026-09-08, three of them, one appearing in the public practitioner
catalog.

- **`FlowOSUser.InternalAccountReason`** carries the mark. Presence *is* the mark — there is no
  separate boolean, so "internal for no stated reason" cannot be expressed.
- **The address is never the rule.** `syntez@flowos.in.ua` is the reference studio's host: a real
  person on the same domain as two service accounts. A naming or domain convention would hide
  them, which is a worse defect than the one it fixes. `SitemapEndpointTests` keeps that case as a
  standing assertion so the shortcut cannot be reintroduced quietly.
- **It is not a role and not a status.** A role is authorization or a facet, and a human operator
  holds `PlatformAdmin` too. `Status.Suspended` is a moderation *action* someone must remember to
  take — #4859/#4888 shipped exactly that path, and the same accounts were still public a week
  later. The mark says what the account *is*, so exclusion needs nobody's intervention.
- **Modules read it through `IInternalActorDirectory`** (`BuildingBlocks.Application`), because
  the mark lives on Platform's aggregate and no business module may reference Platform. Same shape
  and same reason as `IProEntitlementQuery`; it adds no edge to the module dependency graph.

**Discovery surfaces exclude internal accounts; relationship surfaces do not.** The practitioner
catalog, the sitemap and the feed's discovery rows are the platform *offering* people to a viewer,
and a service account has no business being offered. A follower list or a teacher's student list is
derived from edges that actually exist — hiding one there would leave the list disagreeing with its
own count and would conceal a real relationship rather than a listing artefact. If a service
account has formed edges, the fix is to remove the edges, not to hide them.

### Dimension 2 — Platform Authorization Roles (infra rights, no trust)

Platform roles grant cross-tenant or platform-scoped operational rights. These are the
only formal authorization grants in the system. They carry no trust implications.

Operator roles are **graded and hierarchical**: `Owner ⊇ Admin ⊇ Operator ⊇ Support`, and a person holds
exactly one (DEC-138).

| Platform role | Code | Lowest role that may act |
|---|---|---|
| Support | `SupportAdmin` | reads: people lookup, studio and practitioner directories, subscription detail, data-export state, audit log — every personal-data read audited |
| Operator | `PlatformOperator` | lock/unlock account, end sessions, studio and practitioner suspend/reactivate, feedback status, dunning and trial actions, create invoice |
| Admin | `PlatformAdmin` | merge, Telegram-binding revoke, **role grant/revoke for Support and Operator**, confirm invoice settlement, outbox requeue, metrics, legal editing |
| Owner | `PlatformOwner` | everything, plus granting or revoking **Admin** and **Owner** |

A policy names the lowest role that may act and admits every role at or above it (`platform.support`,
`platform.operator`, `platform.admin`, `platform.owner`, built from `PlatformRoleHierarchy`). `BillingAdmin`
stays unused. Roles are granted and revoked from `/platform/roles` with a required reason and an operator
audit entry; the last Owner cannot be revoked, and a revoke updates the security stamp so it takes effect on the
next request. The config seeder (`Platform:Admins`) still grants Admin. See DEC-138 (which supersedes DEC-134
§1–§3).

There are no tenant-scoped authorization roles. The legacy "Studio roles"
(StudioOwner, StudioAdmin, Instructor, Receptionist, Client) are dissolved — they
are replaced by the facet model above and have no authorization significance.

#### The owner and the administrators of a space (DEC-257, #7435)

Inside the Host facet a space has two kinds of person: its **owner** and its **administrators**. The `Host` role is still the claim that a person works in a studio, and it stays behind every
`StudioStaff` gate — an administrator holds it, so they can do everything a studio does. (DEC-279 D27-A2, #7482: the groups `/clients`, `/bookings`, `/bookings/waitlist`, `/orders` and the space lens of `PeopleClient` all hold it — the Blazor client asks `ISpaceStaffGuard`: the role AND the space in the person's own `tenant_id` claim; an account with the claim and no role is refused.) What they cannot do is the owner's three areas:

| Owner-only area | Where it is enforced (server, not a hidden button) |
|---|---|
| the tariff and the invoices | `SubscriptionBillingClient` (purchase, cancellation, signer) refuses a studio mutation with `space.owner_only`; `/admin/settings/billing/plans` carries `[Authorize(Policy = SpaceOwner)]` |
| the payment providers | `PaymentProviderConnectionsClient` (connect, rotate, payout, disconnect — a studio subject) refuses with `space.owner_only` |
| deleting the space | the policy `AuthorizationPolicies.SpaceOwner` is ready; **no space-deletion operation exists yet**, and the one that arrives must sit behind it |

How: the policy `space.owner` = the `Host` role **and** `SpaceOwnerRequirement` (the person is the owner of the space in their `tenant_id` claim, asked of `ISpaceOwnership` from a fresh scope). A Blazor
client has no HTTP pipeline in front of it, so it asks `ISpaceOwnerGuard` (the circuit's person, the same `ISpaceOwnership`) before the mutation. An unnamed person or a failed read answers «not the owner».

- **Who is the owner.** The `SpaceMember` row with `Role = Owner` (see `docs/domain/aggregates.md` → *SpaceMember*). A space with no owner row yet is owned by every Host account of it; the migration gives the single Host of a tenant its row.
- **Who is «in» the space.** `ISpaceAuthority` answers «owner or administrator» as the union of an **active** `SpaceMember` row and a `Host` account whose home tenant is the space, so nobody loses access to messages and notes (DEC-262, DEC-271). An invited, not yet accepted person is in neither.
- **Granting and taking away.** Accepting an invitation gives the account the `Host` role and the space as its home tenant; removal takes both back. Both rotate the account's security stamp, because the role and the tenant travel as claims in the cookie. An account holds **one** home space today, so a person who already runs a space of their own cannot also administer another (`space_member.person_has_own_space`).

## Scope Model

- Platform scope: cross-tenant operations; requires a platform authorization role; strictly limited + audited.
- Tenant scope: studio-owned operations constrained by `TenantId`; accessible to the active Host facet.
- Ownership scope: actor can access only own resources where applicable (Student sees own bookings; Teacher sees own sessions).

## Policy Examples

- Teacher facet: view and manage own sessions and attendance only.
- Host facet: manage studio settings and all tenant-local operations; no platform billing.
- Host staff (host representative): manages bookings/attendance/payments on behalf of the Host; no platform billing access.
- Student facet: view and manage own bookings, memberships, payments, orders.
- Platform operator: the lowest role that may act, and every role above it, with a mandatory audit trail (DEC-138).

## Permission Naming Convention

`<context>.<resource>.<action>`

Examples:
- `booking.booking.create`
- `attendance.record.mark`
- `payments.payment.refund`
- `platform.tenant.suspend`

## Audit for Privileged Actions

Required for (mechanism: ADR-0022 / DEC-135 — one central append-only operator trail, audited reads, a single
cross-tenant read path):
- cross-tenant access
- role/permission changes
- payment/refund operations
- integration/security configuration changes

## AppScopeSet — Third-Party App Permission Surface (#5032/#5039)

A **third dimension**, alongside Facet Identity and Platform Authorization Roles above — not a
variant of either. `AppScopeSet` governs what an installed third-party app (`DeveloperPlatform`
module, ADR-0021 — epic child #2, #5035/PR #5173 — and
`docs/architecture/domain/developer-platform-blueprint.md` — epic child #3, #5037/PR #5177) may read
via the public API and receive via webhook. It exists because neither existing dimension answers "what may
an external app touch": Facet Identity is about which human trust-role an *actor* holds; Platform
Authorization Roles grant infra rights to platform *staff*. An app is neither — it is a third party a
tenant has installed, and it needs its own, narrower grant shape.

### Why AppScopeSet is orthogonal, not derived from Host/facet

**The Host facet cannot be decomposed into app scopes, because it isn't decomposed at all.** Today
"Host facet: manage studio settings and all tenant-local operations" (Policy Examples, above) is one
undifferentiated grant — there is no admin-vs-teaching, or billing-vs-scheduling, split inside it to
reuse. Deriving `AppScopeSet` from the Host facet has exactly two possible shapes, and both are wrong:

1. **Grant an installed app the Host facet's own scope.** An app would receive the studio's *entire*
   tenant-local surface — including Payments, the Trust ledger, and pedagogy content — which is
   precisely what the epic's out-of-scope list (blueprint §2) forbids. A facet is not fine-grained
   enough to hand to a party that is not a trusted human actor.
2. **Decompose the Host facet into fine-grained internal permissions first, then reuse those for
   apps.** This is a real, separate, larger project — rewriting how every tenant-local authorization
   check is expressed — not a side effect of shipping four new aggregates. It would also couple two
   things that must be able to change independently: an internal refactor of how Host-facet checks are
   implemented should never silently change what an already-installed third-party app can reach.

**The two dimensions also answer different questions about different subjects.** Facet Identity asks
*who is this person, and what do they trust-bear* — a Host is a human (or their staff) who opened the
studio. `AppScopeSet` asks *what data may this installed app's code touch* — the app is not a person,
carries no Довіра, and its access is a property of what the studio *consented to install*, not of any
human's role. Collapsing the two would let a facet change (a new Host permission) silently widen every
installed app's reach, which is exactly the silent-grant failure mode the scope-widening rule below
exists to prevent.

### Scope taxonomy — closed, versioned, tiered by data sensitivity

`AppScopeSet` is a **closed, versioned enum** — never wildcard or free-text (blueprint §3). Each entry
carries a **data-sensitivity tier**, and the tier — not the owning module — is what governs how a scope
is presented at consent time and how cautiously it is granted:

| Tier | Meaning |
|---|---|
| **Operational** | Scheduling/booking/membership-lifecycle/operational-attendance/shop-leasing facts — no PII beyond an internal identifier reference. |
| **Client — Basic** | A client's name and contact *status* only (not the contact value itself). |
| **Client — Full** | A client's full profile. |

The v1 scope list (blueprint §2's in-scope event surface — the API-surface child #12 designs the
concrete command list; this table fixes the *permission* granularity, not the endpoint shapes):

| Scope | Tier | Grants read + webhook delivery for |
|---|---|---|
| `Scheduling.Read` | Operational | `ScheduleCreated`/`Updated`, `SlotSeriesOpened`, `SlotInstructorAssigned`, `HallUpdated`, `AvailabilityBlockRecorded` |
| `Booking.Read` | Operational | `BookingCreated`/`Confirmed`/`Cancelled`, `WaitlistEntryCreated`/`Promoted`/`Expired`, `TrialClassClaimed` |
| `Membership.Read` | Operational | `Purchase`/`Cancelled`/`Activated`/`Expired`/`Suspended`, `PlanCreated`/`Updated`, `VisitConsumed` — lifecycle only, no financials |
| `Attendance.Read` | Operational | `AttendanceMarked`, `ParticipantMarkedPresent` only — explicitly **not** `TrustSignalIssued`, which no scope ever grants |
| `Client.ReadBasic` | Client — Basic | Name and contact status only |
| `Client.ReadFull` | Client — Full | Full client profile |
| `Shop.Read` | Operational | `OrderPlaced`/`Cancelled`, `ProductCreated` — non-payment only |
| `Leasing.Read` | Operational | `HostLeaseProposed`/`Activated`/`Ended`, `RentChargeRecorded`/`Settled` — non-payment only |

No scope exists for Payments, the Trust ledger, ContentHub/LearningPaths, Relationships core, or
Gamification — matching the blueprint's hard excludes exactly, because a scope that doesn't exist
cannot later be silently loosened by a consent-flow bug.

**Naming is deliberately its own namespace, not the internal `<context>.<resource>.<action>`
convention above.** The internal convention gates FlowOS's own code paths; `AppScopeSet` gates a
different subject entirely — an external app. Sharing one string format would let a copy-paste turn an
internal permission into what reads like a valid app-facing grant, or vice versa; keeping them visually
and structurally distinct (`Client.ReadFull` vs. `payments.payment.refund`) makes that confusion harder
to make by accident.

### Scope-widening and versioning — never a silent grant

- **A published app version's declared `AppScopeSet` is immutable.** Widening what an app can access
  is **publishing a new app version**, never an edit to a live one.
- **An installed app's actual grant is a consented subset of its version's declared scopes**, and
  moving to a version that declares a wider scope set requires the tenant's **explicit re-consent** —
  the studio sees exactly which new scope was added and approves it, or the install stays on the old
  version's grant.
- **There is no silent-widening path.** A version bump that does not touch `AppScopeSet` never touches
  consent; a version bump that does touch it always does. This is the same rule
  `docs/architecture/domain/developer-platform-blueprint.md` §1.2/§1.3 states at the aggregate level —
  restated here because this is the document a future authorization change is checked against.
