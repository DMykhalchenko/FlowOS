# DeveloperPlatform Blueprint — third-party apps via public API + webhooks

Trace ID: TRC-DEVPLAT-BLUEPRINT-001
Parent epic: #5032 (M10 — Developer Platform & Third-Party Apps)
Issue: #5037
Related:
- ADR-0021 (`docs/adr/0021-third-party-apps-via-public-api-and-webhooks.md`) — Model A ratified: apps
  run entirely outside the FlowOS process; this blueprint is the domain model that decision implies.
  Epic child #2, #5035/PR #5173.
- DEC-114 (`docs/domain/decision-log.md`) — `DeveloperAccount`/`AppRegistration` ratified `IPlatformOwned`;
  `TenantAppInstallation`/`WebhookDelivery` stay `ITenantOwned`.
- DEC-094 rule 6 — merchant-of-record posture; why no payment scope reaches a third-party app.
- `docs/architecture/extensibility.md` — Provider Registry Model this module generalizes outward.
- `docs/architecture/capability-catalog-and-extensions.md` — the no-untrusted-plugin-loading invariant
  ADR-0021 preserves rather than amends.
- `docs/architecture/domain/open-core-boundary-blueprint.md` — structural template this blueprint follows.
- `docs/architecture/module-boundaries.md` — module map this blueprint's `DeveloperPlatform` section
  (epic child #4, #5038/PR #5184) extends.
- `docs/architecture/authorization-model.md` — `AppScopeSet` permission-surface extension (epic child
  #5, #5039) is a sibling doc to this one, not restated here.
- `docs/product/trust-economy.md` — the real Trust ledger `AppMisconductReport` (epic child #6, #5040)
  deliberately does not touch; named here only as an out-of-scope boundary (§2).

Status: **Authored.** Domain model for a module that does not exist in `src/` yet — this blueprint runs
ahead of the code, matching DEC-114's own stated pattern (the cheap moment to decide shape is before the
file exists). Two sibling docs are cross-referenced rather than restated here: the authorization-model
extension (epic child #5, #5039) and the AppMisconductReport design (epic child #6, #5040).

**Placement & licence (DEC-367, owner ruling 2026-09-30).** `DeveloperPlatform` is an **open-kernel**
module: it lives under `src/Modules/DeveloperPlatform/` (Domain/Application/Infrastructure, host
composition in `src/Web/`), licensed **Apache-2.0**, every authored file carrying
`SPDX-License-Identifier: Apache-2.0` (DEC-083) — **not** `pro/`. The public API + webhook surface is a
base, manual-right capability (the open platform's published seams), not the at-scale automation
`pro/Integrations` holds, so it sits on the Free side of the open-core Function axis
(`open-core-boundary-blueprint.md` §2–3). This is what unblocks the module scaffold: the first source
file is the first to meet `LicenseHeaderBoundaryGuardTests`. **Installs are available on both Free and
Pro tiers** — installing an app is not Pro-gated; what an app may *do* is bounded by its scope grants and
the §2 event surface, not by the installing studio's tier.

---

## Purpose

Give the `DeveloperPlatform` module (#5032) its aggregate model, event catalog, and security spine
before any Feature/Task implementing it is opened, per the epic's own ordering (documentation children
#1–#6 precede domain/implementation children #7–#13). It answers:

1. What are the four aggregates, their invariants, and the domain events each raises?
2. What is the v1 in-scope / out-of-scope event surface a third-party app can touch?
3. What is the security spine (SSRF guarding, per-(tenant,app) secrets and rate limiting, scope
   data-sensitivity tiering) that makes Model A (ADR-0021) safe without runtime code isolation?
4. What open implementation constraint must a future Feature/Task close — the delivery-time vs.
   enqueue-time re-authorization gap identified during the epic's design pass?

It does **not** re-decide the process/distribution model (settled in ADR-0021) or the tenancy scoping
of the four aggregates (settled in DEC-114). It does not design the `AppScopeSet` permission surface in
full (epic child #5) or the `AppMisconductReport` mechanism (epic child #6) — both are named where they
touch this model and designed in their own docs.

---

## 1. Aggregate model (four aggregates, DEC-114 scoping)

| Aggregate | Scope (DEC-114) | Why |
|---|---|---|
| `DeveloperAccount` | `IPlatformOwned` | A developer exists before any studio installs anything, may never be associated with a studio, and must outlive every tenant uninstalling their apps. |
| `AppRegistration` | `IPlatformOwned` | One published app serves many tenants; its identity, version history, and listing visibility are properties of the app, not of any installing studio. Private/studio-only visibility is an attribute on the registration, not a change of owner. |
| `TenantAppInstallation` | `ITenantOwned` | The install — its consent, its scope grants, its per-(tenant,app) derived signing secret — exists only in the relation between one studio and one app. |
| `WebhookDelivery` | `ITenantOwned` | Each delivery attempt exists only in the relation between one studio's installation and one event. |

### 1.1 `DeveloperAccount`

**Lifecycle:** registration → verification → (optional) suspension → reinstatement, entirely
independent of any tenant.

**Invariants:**
- A `DeveloperAccount` carries no `TenantId` (`PlatformScopeInvariantTests`).
- Suspension is two-tier and never automated: **developer self-suspend** (the developer pulls their own
  account/apps) and **platform/abuse suspension**, severity-split, always with human review. Neither
  path is a background job's decision.
- Suspending a `DeveloperAccount` cascades same-commit to every `AppRegistration` it owns, which in turn
  cascades to force-revoke every `TenantAppInstallation` of those apps (§3).

**Indicative commands:** `RegisterDeveloperAccount`, `VerifyDeveloperAccount`, `SuspendDeveloperAccountSelf`,
`SuspendDeveloperAccountForAbuse`, `ReinstateDeveloperAccount`.

**Domain events:** `DeveloperAccountRegistered`, `DeveloperAccountVerified`, `DeveloperAccountSuspended`,
`DeveloperAccountReinstated`.

### 1.2 `AppRegistration`

**Lifecycle:** submission → (review-gated **or** self-service) publication → versioning → listing
visibility change → deprecation. The epic ratifies **both** submission paths coexisting (owner-confirmed
"support both models"), not one superseding the other.

**Invariants:**
- Identity, version history, and listing visibility (public-listed vs. private/studio-only) belong to
  the registration, never to an installing tenant.
- **Scope-widening on an installed app requires a new app version + explicit re-consent — never a
  silent grant.** A published app's declared `AppScopeSet` is immutable per version; widening it is
  publishing a new version, not mutating the old one.
- No payment-touching scope may ever be declared by any version (DEC-094 rule 6).
- **Which path needs review (owner ruling 2026-12-14):** self-service publishes only a private app without
  `Client.ReadFull`; a public app, or that scope, needs a reviewed version. Going public requires every published
  version to be a reviewed one.

**Indicative commands:** `SubmitAppForReview`, `PublishAppVersionSelfService`, `ApproveAppSubmission`,
`RejectAppSubmission`, `SetAppVisibility`, `DeprecateAppVersion`.

**Domain events:** `AppRegistrationSubmitted`, `AppVersionPublished`, `AppSubmissionApproved`,
`AppSubmissionRejected`, `AppVisibilityChanged`, `AppVersionDeprecated`.

### 1.3 `TenantAppInstallation`

**Lifecycle:** install (with consented scope subset) → (optional) scope re-consent on new version →
uninstall (studio-initiated) or force-revoke (system-initiated, on suspension cascade).

**Invariants:**
- **Consent is a strict subset of the app version's published scopes** — an installation can never hold
  a scope the app never declared.
- **Who may install (owner ruling 2026-12-14):** a private app is installed only by a studio where the person behind
  the developer account is an owner or administrator; a public app by any studio. The same applies to a new consent: a studio that installed a public app which was later
  made private keeps what it consented to, and accepts no new version unless the developer manages it.
- **Webhook signing secret is derived per (tenant, app) pair**, never per app globally and never per
  tenant globally — a leaked secret from one studio's installation compromises only that pair (§3).
- **Revocation is synchronous within the same transaction**: invalidate tokens, tombstone the
  installation, and raise `TenantAppUninstalled` via the outbox, all in one commit — never a
  fire-and-forget cleanup job.
- **Every grant and every revoke IS the audit trail.** There is no separate audit write path to keep in
  sync; the event stream itself is the record.

**Indicative commands:** `InstallApp`, `GrantAppScopeConsent` (new-version re-consent only), `UninstallApp`,
`ForceRevokeInstallation` (outbox-consumer-driven, never user-facing).

**Domain events:** `TenantAppInstalled`, `TenantAppScopeConsentGranted`, `TenantAppUninstalled`,
`TenantAppForceRevoked`.

### 1.4 `WebhookDelivery`

**Lifecycle:** enqueue (on an in-scope domain event, via the outbox — ADR-0015) → delivery attempt(s)
with bounded retry/backoff → terminal `Delivered` or terminal `Failed`.

**Invariants:**
- **Retry/backoff is bounded as an aggregate invariant**, not left to the delivery worker's
  configuration — an unbounded retry is not an accident this aggregate's shape can permit.
- **A class held by a teacher in a rented hall is not the hall studio's event** (owner ruling 2026-12-14): it carries
  the hall's tenant, and no webhook is queued for it.
- **One webhook address per app registration** (owner ruling 2026-12-14), the same for every studio.
- **A terminal `Failed` state after retry exhaustion is visible to the studio, never a silent drop.**
- **Authorization is re-checked at delivery time, not only at enqueue time** — see §4, the open
  constraint this blueprint hands to implementation.
- **SSRF guarding applies to the destination URL at both registration time and delivery time** (§3) —
  registration-time validation alone is insufficient because DNS can be re-pointed between the two.

**Indicative commands:** `EnqueueWebhookDelivery`, `RecordWebhookDeliveryAttempt`,
`MarkWebhookDeliveryDelivered`, `MarkWebhookDeliveryFailed`.

**Domain events:** `WebhookDeliveryEnqueued`, `WebhookDeliveryAttempted`, `WebhookDeliveryDelivered`,
`WebhookDeliveryFailed`.

---

## 2. v1 event surface — in scope vs. out of scope

Copied from #5032's own scope statement; this blueprint does not restate it with different boundaries,
because the epic is the ratifying source and drift between the two would leave a reader unsure which to
trust.

**In scope (administrative/workflow-automation surface):**

| Domain | Events an app may subscribe to / act through |
|---|---|
| Scheduling | `ScheduleCreated`/`Updated`, `SlotSeriesOpened`, `SlotInstructorAssigned`, `HallUpdated`, `AvailabilityBlockRecorded` |
| Booking | `BookingCreated`/`Confirmed`/`Cancelled`, `WaitlistEntryCreated`/`Promoted`/`Expired`, `TrialClassClaimed` |
| Membership (lifecycle only, no financials) | `Purchase`/`Cancelled`/`Activated`/`Expired`/`Suspended`, `PlanCreated`/`Updated`, `VisitConsumed` |
| Attendance (operational subset only) | `AttendanceMarked`, `ParticipantMarkedPresent` — explicitly **not** `TrustSignalIssued` |
| Client (tiered by data sensitivity) | `Client.ReadBasic` (name/contact status only) and `Client.ReadFull` (full profile) as separately grantable scopes |
| Shop/Leasing (non-payment studio ops) | `OrderPlaced`/`Cancelled`, `ProductCreated`, `HostLeaseProposed`/`Activated`/`Ended`. **`Leasing.Read` excludes the rent-charge payment events `RentChargeRecorded`/`Settled`** (DEC-367, owner 2026-09-30) — payment-touching, out by the all-Payments hard exclude below (DEC-094 rule 6). |

**Out of scope (v1, hard excludes — not deferred, rejected):**

- **All Payments/financial data and any payment-touching app** (DEC-094 rule 6 merchant-of-record posture).
- **The Trust ledger entirely** — `TrustLedger`, `TrustSignalIssued`, `ActEntryAppended`,
  `DisciplineMasteryBaseGranted`. Widening its actor list to include "Developer" under this epic's
  timeline is explicitly rejected as premature — a future DEC/M7-taxonomy-governance decision.
- **Relationships core** — `TeacherClientActRecorded`, `FollowSevered`/`Blocked`,
  `StudentDisciplinePreferencesSet`.
- **ContentHub/LearningPaths** — the teaching/pedagogy functionality this epic deliberately excludes.
- **Gamification** — `AchievementUnlocked`, `PointsAwarded`.
- **Sandboxed/isolated-runtime plugin execution and vendor-source-merge distribution** — rejected
  alternatives per ADR-0021, not deferred scope.

---

## 3. Security spine

Model A's trust boundary (ADR-0021) is the network edge, not runtime code isolation — everything below
is how that boundary is actually held.

- **SSRF guarding on developer-supplied webhook URLs**, validated at **both** registration time and
  delivery time: reject loopback addresses, private/internal ranges, internal infrastructure hosts, and
  cloud-metadata endpoints. Registration-time-only validation is insufficient — DNS can be re-pointed
  between registration and any later delivery.
- **Webhook signing secret derived per (tenant, app) pair**, never per app globally — a compromised
  secret exposes exactly one studio's relationship with exactly one app, never every studio that
  installed it and never every app one studio installed.
- **Rate limiting enforced per (tenant, app) pair, not per app globally** — one studio's traffic pattern
  cannot exhaust another studio's allowance against the same app, and one app cannot exhaust a studio's
  allowance against a different app.
- **`AppScopeSet` is organized by data-sensitivity tier, not entity type alone** (e.g. `Client.ReadBasic`
  vs. `Client.ReadFull` as separately grantable scopes) — a closed, versioned enum, never
  wildcard/free-text. Scope-widening on an installed app requires a new app version and explicit
  re-consent (§1.2), never a silent grant.
- **Suspension cascades same-commit** to force-revoke every affected `TenantAppInstallation` via an
  outbox consumer — a `DeveloperAccount` or `AppRegistration` suspension is not fully applied until
  every installation it should invalidate has been (§1.1).
- **Two-tier suspension due process**: developer self-suspend, and platform/abuse suspension that is
  always severity-split with human review — never an automated decision on either tier. The abuse-tier
  review is done by the **`platform.operator`** role (DEC-367, owner 2026-09-30).
- **Every grant/revoke IS the audit trail** — no separate audit write path to fall out of sync with the
  event stream (§1.3).

---

## 4. Open implementation constraint: delivery-time re-authorization

**Identified during the epic's design pass, not resolved by this blueprint — named here so no
implementing Feature/Task can silently skip it.**

A webhook can be enqueued while a `TenantAppInstallation` is valid and then delivered after that
installation has been revoked mid-flight — a studio uninstalls an app, or a suspension cascade
force-revokes it, in the window between enqueue and actual delivery. If authorization is checked only at
enqueue time, a revoked installation can still receive one or more deliveries that were already queued.

**The constraint an implementing Feature/Task must close:** `WebhookDelivery`'s delivery attempt must
re-check authorization (installation still valid, scope still granted) **at delivery time**, not only at
enqueue time, and must not deliver — moving instead to a terminal non-delivered state — if the
installation is no longer valid. This is listed as an aggregate invariant in §1.4 and repeated here
because it is the one place in this design where "enqueue-time looked correct" is not sufficient
evidence that "delivery-time is still correct" — the two can diverge, and only a second check at
delivery time closes the gap.

---

## 5. Relationship to the Provider Registry Model

This module generalizes `extensibility.md`'s Provider Registry Model (a catalog of pluggable external
parties, per-tenant configuration state) outward to third-party developers, but does not merge into it —
see ADR-0021 §Decision. Concretely:

- Internal providers (payment/notification/storage/social) stay in-tree, FlowOS-authored, and executed
  in-process; nothing here changes `extensibility.md`'s "Adding a new provider" procedure.
- `AppRegistration`/`TenantAppInstallation` are a **new, sibling catalog** for external, untrusted
  parties, whose only contract with FlowOS is the public API + webhook surface in §2 — never an
  in-process adapter interface.
- `capability-catalog-and-extensions.md`'s "No dynamic/untrusted plugin loading" line is unaffected: no
  third-party code is ever loaded by this module.

---

## 6. Scope boundary (what this blueprint unblocks vs. defers)

**Unblocks now:**
- Epic child #4 — a `DeveloperPlatform` section in `module-boundaries.md`, using the four aggregates and
  scoping from §1.
- Epic child #7–#10 — the four aggregates' own Feature/Task decomposition, using §1's invariants and
  events as the starting model.

**Explicitly deferred to sibling docs (separate nodes):**
- Epic child #5 — `AppScopeSet`'s full permission-surface design (`authorization-model.md` extension).
  §3 states the tiering *principle*; the sibling doc states the actual scope taxonomy.
- Epic child #6 — the `AppMisconductReport` mechanism and its cross-reference into
  `trust-economy.md`'s invariants (why it does not touch the real Trust ledger yet).
- Public API surface shape and the OAuth-style per-tenant install/consent flow's concrete protocol
  (epic child #12; token, flow, credential, revocation and secret-key decisions proposed in ADR-0028, #6635) — this blueprint fixes the domain model the API sits on top of, not the API contract
  itself.
- Rate limiting's concrete algorithm/thresholds (epic child #13; proposed in ADR-0028) — §3 states the boundary (per
  (tenant,app)), not the mechanism.

---

## Net

Model A (ADR-0021) implies four aggregates, split `IPlatformOwned`/`ITenantOwned` per DEC-114: developer
and app identity are platform-scoped; installation and delivery are tenant-scoped. The v1 event surface
is an administrative/workflow-automation slice with payments, the Trust ledger, pedagogy, relationships,
and gamification hard-excluded. Safety comes from a network-edge trust boundary — scoped tokens,
per-(tenant,app) secrets and rate limits, SSRF-guarded webhook destinations, same-commit revocation
cascades — not from running or sandboxing third-party code. One implementation constraint is
handed forward explicitly rather than left implicit: webhook delivery must re-authorize at delivery
time, because enqueue-time validity is not delivery-time validity. The next nodes are the
`AppScopeSet` permission-surface extension (#5) and the `AppMisconductReport` design (#6).
