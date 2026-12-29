# Data Retention

Trace ID: TRC-DATA-RETENTION-001

## Scope

Retention guidance for:
- audit logs
- notification logs
- payment records
- booking history
- attendance history
- analytics events
- integration logs
- personal data
- deleted tenants

## Recommended Retention (Initial)

- Audit logs: 24 months (or longer if contract/compliance requires)
- Notification logs: 12 months for `notification_requests` (owner, 2026-10-29 — see [*Notifications ruling (#8685)*](#notifications-ruling-8685))
- Payment records: 60+ months (based on legal/accounting needs)
- Booking/attendance history: 24-36 months
- Analytics events: 12-24 months aggregated strategy
- Integration logs: 3-12 months depending on sensitivity
- Personal data: minimum necessary, policy-driven lifecycle
- Deleted tenants: quarantine/archive window before irreversible purge

## Compliance Considerations

- align retention with GDPR and local legal obligations
- define legal hold exceptions

## Backup Interaction

- retention policy must include backup retention alignment
- deleted/anonymized data handling in backups needs documented approach

## Deletion/Anonymization Strategy

- irreversible deletion for non-required data
- anonymization where historical analytics must be preserved
- auditable deletion workflows

## How a subject request is actually fulfilled today (#3860)

The three lines above are **intent**. This section is the mechanism, and the gap between them is
deliberate and tracked.

A person asks for an export or a deletion from the Приватність settings tab, or through the Meta
data-deletion callback (#3855). `PrivacyRequest` (Platform module, platform-scoped — the account spans
tenants) records it and raises `DataExportRequested` / `AccountDeletionRequested` onto the outbox.

**Fulfilment is performed by a human, out of band.** There is no automated erasure pipeline. What the
product provides is the record that the work was done:

- **`/platform/privacy-requests`** — the operator queue, gated on `AuthorizationPolicies.PlatformAdmin`
  (never a studio's `Host`: the request concerns a whole account, which spans studios). Pending oldest
  first, because the queue is driven by a deadline.
- **`PrivacyRequestStatus`** — `Requested` → `Completed` | `Rejected`. Terminal is terminal; the
  aggregate refuses a second resolution so the record of *who* discharged the obligation, and *when*,
  cannot be overwritten. A refusal requires a reason; a completion does not.
- **The audit trail lives on the aggregate** (`ResolvedBy`, `ResolvedAtUtc`, `ResolutionNote`), not in
  the retired `AdminAuditLog` (migrated into the central operator trail and dropped in #5971, ADR-0022): that table was keyed by `TenantId`, and a platform-scoped action has no honest tenant
  to write there.
- **`PrivacyRequestCompleted` / `PrivacyRequestRejected`** reach the outbox and, since #3883, reach the
  **subject** through an outbox consumer — addressed as an actor, because a privacy request spans
  studios. The arrival pair reaches whoever currently holds a platform admin role. Neither carries the
  operator's resolution note: it is an internal audit record, and the subject-facing payload does not
  declare the field at all.
- **A request nobody answered is re-alerted** (#3915). The arrival alert fires once, from the outbox, so
  a request that arrived while no account held the role — or one alerted and forgotten, or one created
  before those consumers shipped — would otherwise never be mentioned again. A six-hourly sweep selects
  requests still `Requested` whose `AdministratorsAlertedAtUtc` is null or older than a week, and alerts
  the current role holders. The stamp records that somebody was **actually told**, never that an attempt
  was made: an alert into an empty room must leave the request findable by the next sweep.
- **A request three weeks old is escalated once, before the promise is missed** (#4621). The reminder
  above repeats on a cadence and says the same thing each time, which is what makes it easy to stop
  reading, and the overdue mark below only appears on the day the promise is already broken. The same
  sweep therefore runs a second pass: a request still `Requested` **21 days** after it was made, never
  escalated, raises `privacy.export_overdue_escalation` / `privacy.deletion_overdue_escalation` through
  the same platform-admin fan-out (email + in-app) as every other platform alert, and logs a warning —
  **after** the send and branched on whether anybody was reached, so an escalation into an empty room is
  not recorded as one that happened. It fires **once** — guarded by `EscalatedAtUtc` on the request, not
  by a correlation key, because the email channel's uniqueness index counts only a still-`Requested` row
  and would let a second attempt through after the first was sent. The escalation stamps the alert clock
  too, *and* the reminder pass is told which requests it touched, so a request whose stamp was lost to a
  mid-fan-out failure still cannot draw a routine reminder in the same cycle.

  There is no upper age bound, deliberately: the first tick after a deploy escalates the whole existing
  backlog, which is the point. So the copy states the **policy** — open past three weeks, due within one
  month of the request — and never the arithmetic; a body computing "about a week left" would tell an
  operator in writing that a 200-day-old request had time on it. The age of the individual request lives
  on the queue, which is where the message sends them.

### The deadline

GDPR Art. 12(3) — "without undue delay and in any event within one month". The operator queue derives a
request's age from `RequestedAtUtc` at render and marks it overdue past **30 days**. The threshold is
deliberately not stored: a deadline recomputed from the request date cannot drift out of sync with it,
and the policy can be amended without a migration.

Both dates — the 30-day promise and the 21-day escalation that protects it — live together in
`PrivacyResponseDeadlines` (#4621), so the signal and the deadline cannot drift apart. An alert fired
*at* the deadline is an alert raised after it is too late to act on; nine days is what the escalation
buys.

### Ruling — the subject's address is captured when a completed DELETION is handled (#3915)

**Decision: yes, snapshot — for `PrivacyRequestCompleted` on an `AccountDeletion` and for nothing else.**

The question is narrow and the answer either way costs something, so both sides are recorded.

**What forced it.** The subject is addressed as an actor, and the email worker resolves the address at
**send** time from the Identity account. Erasure is out of band and performed by a human, so a completed
deletion could be requested, queued, and then find no address at all: the person who asked to be
forgotten is never told that they were, and the failure is recorded as `recipient_has_no_email` with no
retry. This is the one message in the product whose recipient the product itself is destroying.

**What this closes, and what it does not.** Capturing at handling time closes the
*resolve-then-delete* order completely: the address is read while the account is certainly present, and
the window that used to be the width of an email-worker tick is gone. It does **not** close
*delete-then-resolve*. The capture runs when the `PrivacyRequestCompleted` event is drained, which is
strictly after the operator resolved the request, so an operator who deletes the account first still
reaches a lookup that finds nothing — the same outcome as before, and the completion still cannot reach
that person. **Until that is fixed, the ordering rule stands: resolve the request, then delete the
account.**

Making it order-independent means capturing the address where the subject is certainly present — on
`PrivacyRequest` at the moment it is **made** — which puts an email address on an open request for its
entire life (weeks, by the deadline this queue serves) rather than for a delivery window. That is a
strictly larger retention footprint bought for a strictly smaller failure, and it is a ruling of its own
rather than an extension of this one. **Open, not decided.**

**What it costs.** An email address written onto a notification row is a copy of personal data outside
the account, in a table that is not where anyone looks for it. Left unbounded, it would mean a completed
erasure that still leaves a live identifier behind — the exact failure the erasure was for.

**So the copy is bounded on every axis available:**

- **Which messages** — only where the account may not survive until send time. Today that is a completed
  account deletion, decided by an override on one handler rather than a flag any caller can set. A
  completed *export* deleted nothing; a *rejected* deletion deleted nothing.
- **What is copied** — the address, and nothing else about the person.
- **On which channel** — the email leg only. An in-app row is marked `Sent` inside `Create()` rather than
  through `MarkSent`, so the scrub below would never run on it and the address would sit there for as
  long as the row exists. An in-app notification also has no address to deliver to.
- **For how long** — until delivery is over. `NotificationRequest.ForgetRecipientAddress()` drops the key
  on `MarkSent`, and on `MarkFailed` once no retry is coming. It is kept while a retry is still due,
  because dropping it there would strand the delivery the capture exists for.
- **Not in the event log.** `NotificationRequested` is serialised whole into the outbox in the same
  transaction and nothing purges outbox payloads, so the address is stripped from the event before it is
  raised. Otherwise the bound above would hold for the row and fail for the table that keeps everything.
- **Where it can be read** — the email dispatcher prefers it over the account lookup; no surface renders
  it, and it is not a template parameter.

**A known hole in the bound:** the scrub runs on a terminal delivery state, and a row that never reaches
one keeps the address. The live case is a deployment with no SMTP configured — the email worker returns
before touching the queue (not-configured is deliberately not failure), so the notification stays
`Requested` indefinitely. A time-based sweep over undelivered rows carrying the key would make the bound
a mechanism instead of a property of the happy path; it is not built.

**The alternative considered and rejected:** state in the spec that a completed deletion cannot reach a
person whose account is already gone, and rely on operators resolving the request *before* deleting.
That is what the product does today, it is what #3883 named as a hole rather than closed, and it makes
the one confirmation a data subject is owed depend on the order two unrelated manual steps happen in.

**What this does not fix.** The in-app copy of the same notification survives the deletion and can never
be read — nobody can sign in to an account that is gone. That is not worth special-casing: the row is
harmless, and email is the channel that carries this message.

### Ruling — delete-then-resolve is enforced at the point of resolution, not closed by capturing earlier (#3921)

**Decision: no, `PrivacyRequest` does not capture the subject's address at the moment the request is
made.** The alternative — reading it on `Request()` instead of on `Complete()` — closes the other
ordering completely, but the cost is not symmetric with the win: it puts an email address on every open
`AccountDeletion` request for its **whole life**, weeks by the deadline this queue serves, to close a
window that already has a cheap, non-destructive answer at the surface where the mistake actually
happens — the resolve action itself.

**What closes it instead.** `GetPrivacyRequestQueueQueryHandler` already resolves whether the subject's
account survives, for every row, so the operator can be shown the truth **before** they click «Виконано»
— not told after the fact that the confirmation silently failed. `PrivacyRequestsPage`'s resolve form now
reads that same signal: completing an `AccountDeletion` request whose account is already gone (the row
already shows «акаунт видалено») shows an inline warning that the subject cannot be told, right where the
operator is about to press the button that would otherwise complete quietly.

**Warn, not refuse.** A hard refusal was considered and rejected: by the time an operator reaches this
screen, the account is already gone — refusing `Complete()` cannot undo that, it can only leave the
request permanently unresolvable, which is worse than the failure it prevents (a GDPR deadline that can
never be met because the aggregate itself blocks the only terminal state left available). The warning
does not change what `PrivacyRequest.Complete()` accepts; it changes what the operator sees before they
choose to click it.

**What this does not fix.** The email still never reaches the subject in this order — nothing can make
it, once the account and its address are gone. What changes is that the operator now knows, at the
moment of resolving, that a subject-facing confirmation will not be sent — instead of it disappearing
into a `recipient_has_no_email` log line nobody reads.

### The open ruling — erase vs anonymise, per module

**Status per module (AUD-PAYM-024, #9069):** the ruling below is made module by module, not once. **Ruled and
shipped: Payments** ([*Payments ruling (#8697)*](#payments-ruling-8697): `Order` and `Payment` anonymised in place,
`StoredPaymentMethod` stays after `EraseToken`; invariant `INV-PAY-041`) and **Notifications**
([*Notifications ruling (#8685)*](#notifications-ruling-8685)). The rows of the draft table that do not name a ruling
are still the open part, and the sentence that follows is true of those rows only.

**For every row that has no ruling, this is the blocking prerequisite for any automated erasure, and it does not exist yet.** Deleting a
person across Booking, Attendance, CRM, Payments and the trust ledger is large and irreversible, and
some of it almost certainly must be **anonymised** rather than deleted: a sealed attendance record and a
trust signal are *other people's* history too, and erasing them rewrites someone else's past.

Until an owner ruling names the treatment per module, no code may erase across modules — which is why
the surface above records human work instead of performing it. A screen that quietly deleted would
pre-empt the ruling in the one direction that cannot be undone.

### Draft ruling (#3878) — PROPOSED, awaiting owner approval

**This table is a draft, not a ruling.** It was produced by surveying every module's domain layer
(#3878) and is recorded here so it can be reviewed in place, next to the mechanism it will govern — it
does not authorise any erasure code until the owner approves it (DoD requires explicit owner sign-off,
not agent inference). Two aggregates already ship a working precedent for the anonymise-in-place shape
recommended below: `Client.Erase()` (CRM) and `StoredPaymentMethod.EraseToken()` (Payments) — both clear
identifying fields while keeping the row, for the same reason this table generalises: the row is also
part of someone else's or the studio's own history.

**Cross-cutting decision needed first:** every module below anonymises by replacing a person-identifying
FK/field with a *sentinel* value rather than nulling it, because several tables have non-nullable
subject/participant slots (a seat, a role, a co-presence record) that cannot go empty without breaking
capacity counts, headcounts, or position ordering for other people. This requires **one shared,
stable "anonymous person" identifier** usable across Booking/Attendance/CRM/Payments/Notifications/
Platform — a shared-kernel decision, not a per-module one. Recommend a well-known reserved GUID (or a
per-tenant tombstone actor) minted once in `BuildingBlocks`.

| Module | Aggregate/Entity | Treatment | Reasoning |
|---|---|---|---|
| Platform (identity) | `FlowOSUser` | **Anonymise, last** | Root identity — every other module's actor/client FK keys off its `Id`. Clear `Email`/`UserName`/`PhoneNumber`/`PasswordHash`/security stamps/`AvatarRef`/`Attribution`; **keep `Id`** as the stable placeholder every other module's anonymised row continues to reference. Must run *after* every other module has anonymised, or those modules still hold a live, resolvable identity. |
| Relationships | `StudentProfile` | Anonymise | `DisplayName`/`Location` directly identify; clear both, keep `ActorId` (→ the same sentinel), `Status`, `CreatedAtUtc`. |
| Relationships | `TeacherStudentEdge` (and likely `FollowEdge`/`FollowBlock` — not yet read, flag for verification) | Retain (anonymised by inheritance) | Carries no PII of its own — only two `PlatformActorId` refs. Deleting the edge on one party's request destroys the *other* party's relationship record, which they have an independent interest in keeping. Privacy is fully inherited from the `FlowOSUser` rows it points to. |
| CRM | `Client` | Anonymise | Existing `Erase()` precedent: clears name/email/phone/`LinkedActorId`, clears `PrivateNote`, sets `IsErased`, blocks further edits. |
| CRM | `ClientInvitation` | Erase (or null the FK/token) | No third-party meaning; token has no residual value once expired/accepted. |
| Relationships | `TeacherStudentInvitation` | Scrub on Accept/Revoke; scrub a lapsed Pending one 7 days after expiry (#6664) | `InviteeName`/`Contact` are only the teacher's recognition label and dedupe key. `TeacherInvitationRetentionWorker` (hourly) nulls both on a Pending row expired past `ExpiredRetention`; the row stays (Status `Pending`, unreachable) as the teacher's link record. |
| Booking | `Booking` | Anonymise | Also the studio's capacity/operating record — cancellation frees a seat for someone else. Replace `ClientId` with the sentinel; keep `SlotId`/`Status`/timestamps/`CancellationReasonCode` when it is a system code; a reason a person typed is cleared on erasure with the student note (`EraseStudentNotesHandler`, INV-BKG-008) and is never in the outbox payload. Clear the nullable `MembershipId` link too. |
| Booking | `WaitlistEntry` | Anonymise | `Position`/`PromotedForBookingId` are load-bearing for other queued people. Replace `ClientId` with the sentinel; keep everything else. |
| Attendance | `ParticipantPart` (on `ActOccurrence`) | Anonymise | A sealed occurrence is joint history for every co-participant; `Subject`/`RecordedBy` feed other people's trust-edge provenance. Replace both with the sentinel (never null — role/single-occupancy invariants need *a* subject present); keep `Role`/`Fulfilment`/`CommitKind`/`Evidence`/occurrence status. |
| Attendance | `IssuedTrustSignal` | Anonymise | One participant's opinion of another — exactly the "erasing rewrites someone else's history" case. Replace whichever end (`Signaller` or `Subject`) is the erasure subject; the other party's received signal is their own history and stays real. |
| Attendance | `AttendanceRecord` (legacy) | Follows Booking | Holds no independent PII — only `BookingId`. Cascades from the Booking ruling above. |
| Payments | `Order` | Anonymise, retain ledger | Ruled in [*Payments ruling (#8697)*](#payments-ruling-8697) below: `ClientId` → a per-row placeholder (not the shared sentinel), `ClientDisplayName` cleared, free-text `Description` scrubbed; the ledger stays. |
| Payments | `Payment` | Anonymise, retain ledger | Ruled in [*Payments ruling (#8697)*](#payments-ruling-8697) below: same shape as `Order`, plus `CallbackData` redacted and `RefundReason` cleared. |
| Payments | `StoredPaymentMethod` | Already ships (precedent) | `EraseToken()` clears the charge-capable `ProviderToken` and revokes, while keeping `TokenHash`/`Display`/timestamps as an audit trail. This is the model the rest of the table follows; ruled unchanged in [*Payments ruling (#8697)*](#payments-ruling-8697). |
| Notifications | `NotificationRequest` | Anonymise in place | Ruled in [*Notifications ruling (#8685)*](#notifications-ruling-8685) below: `RecipientRef` becomes a per-row placeholder (not the shared sentinel), `Parameters` is scrubbed of third-party names and free text, `RecipientAddress` and `ProviderMessageId` are cleared. The old claim that the row «holds no raw contact info once delivery is over» was wrong about `Parameters`, which carries names and notes. |
| Notifications | `NotificationPreference` / `PlatformNotificationPreference` / `PlatformQuietHours` / `PlatformDigestPreference` | Erase | Live configuration, not shared history — nothing else depends on it surviving. |
| Notifications | `PushSubscription` | Erase | Ruled in [*Notifications ruling (#8685)*](#notifications-ruling-8685) below: a device endpoint of a person who no longer exists is deleted with the account. |
| Notifications | `ActionItem` | Erase | Ruled in [*Notifications ruling (#8685)*](#notifications-ruling-8685) below (proposal): a to-do addressed to a person who no longer exists is nobody else's history. |
| Notifications | `TenantNotificationDefaults` | N/A | A studio's own configuration; holds no person. |
| Gamification | `PointTransaction`, `RewardGrant`, `Achievement` | Anonymise (erase also defensible) | No cross-person dependency found — every row is single-actor (the client's own ledger), unlike the trust signals above, which actually live in Attendance's `IssuedTrustSignal`, not here. Anonymise only if tenant-level aggregate analytics (total points issued, achievement counts) rely on historical rows surviving; otherwise straight erase is equally correct. **Owner should pick one** — this is the one row in the table without a forcing reason either way. |
| Gamification | `Reward` / `AchievementType` | N/A | Tenant-defined catalog, not personal data. |

**Open questions for the owner, not yet resolved by this survey:**
1. Approve (or amend) the sentinel-identity design above — it's the one piece every module's anonymise treatment depends on.
2. Gamification: anonymise or straight-erase (see row above) — no technical forcing reason either way, it's a product/analytics call.
3. `FollowEdge`/`FollowBlock` (Relationships) were not individually verified — confirm they follow `TeacherStudentEdge`'s shape before relying on this table for them.
4. ~~Close the `Client.Erase()` gap (`PrivateNote` not cleared)~~ — closed in #7465 (layer 1/3).

**Once approved:** file the follow-up implementation issue (per this issue's DoD — only after the ruling exists), scoped to building the shared sentinel identity first, then per-module anonymise/erase methods following the `Client.Erase()` / `StoredPaymentMethod.EraseToken()` shape.

### Payments ruling (#8697)

Answers the seven questions of #8697 for the Payments module. The owner's answers of 2026-10-26 (agreed
in chat, recorded on the issue) are marked **owner**; anything beyond them is a **proposal** that this
document's approving review ratifies or amends — the owner's approving review on this PR is the ruling.
It governs the Payments half only; the Platform / Booking / Attendance / Notifications rows above are not
changed by it.

| # | Question | Ruling |
|---|---|---|
| 1 | `Order` | **Anonymise in place, keep the ledger (owner).** `ClientId` becomes a per-row placeholder, `ClientDisplayName` is cleared, `Description` (a class title, free text) is scrubbed. Kept: `AmountDueKopecks`, the `SettlementLine`s, `CreatedAt`, `PayByUtc`, `Payee`, `SubjectRefs` (opaque booking keys), `VoidedAt`/`VoidReason`. |
| 2 | `Payment` | **Anonymise in place, keep the ledger (owner).** `ClientId` → per-row placeholder; `ClientDisplayName` and `Description` cleared. `CallbackData` (a raw provider payload that can carry a card mask and payer metadata) is **redacted to nothing** — proposal, as the draft table says "redact" and nothing in the payload is an accounting field (`Status`, `Provider`, `ProviderOrderRef` already hold what the ledger needs). `RefundReason` is **cleared** — proposal: it is free text a host typed, so it can name the client, and the Booking row already clears a typed reason on the same grounds (INV-BKG-008); this reverses the draft's "keep `RefundReason`". `RefundActorId` is the host's id, not the client's — kept. `FailureCode` is a system code — kept. Kept: `AmountKopecks`, `Kind`, `Status`, `Provider`, `ProviderOrderRef`, `RefundProviderTransactionReference`, `AcceptedMethod`, all timestamps. |
| 3 | `StoredPaymentMethod` | **Stays as it is after `EraseToken` (owner).** `TokenHash` and `Display` (last4, expiry) remain as the audit trail; nothing further is cleared. |
| 4 | `QueuedMonobankCallback` | **Drops its ciphertext at the terminal transition (owner)** — that is a property of the callback's own lifecycle, ruled and tracked in the callback issue, not an erasure step. The erasure pass therefore needs no handler for it. |
| 5 | Outbox events already written | **The immutable log stays; no payload is rewritten (owner: the log stays).** Proposal for the open half: a historic `PaymentCreated` keeps its `ClientId` — which resolves to nothing once the CRM client and the identity row are anonymised — and its `Description`; the `Description` in a historic payload is the one residual and is accepted, because rewriting an event after dispatch breaks the guarantee that an event exists iff its commit did (ADR-0015). Events raised **by** the erasure carry no personal data. |
| 6 | Retention floor | **Anonymise now, never delete (owner: keep the ledger).** No delete-after-period job is wanted. The floor the docs imply is 60+ months for payment records (line 22 above, «based on legal/accounting needs»); that figure is a recommendation, and **the legal confirmation of the actual period is still open** — it changes nothing here, because nothing is deleted, but a future delete-after-period would need it first. |
| 7 | Sentinel | **A per-row placeholder, not the shared sentinel (owner).** The placeholder is generated for each erased row, so two erased clients of one tenant collide with nothing. Verified: the only client-bearing unique key, `uq_stored_payment_methods_active_token` (tenant, `client_kind`, `client_id`, provider, `token_hash`, filtered to Active; migration `20260827214725_PaymentClientIdKind`), is on a row `EraseToken` revoked first, so the placeholder cannot reach it. This leaves the shared-sentinel question above open for the other modules; Payments does not wait on it. |

**What survives, stated once:** every amount, status, provider reference and timestamp of every `Order`
and `Payment`, so that `OutstandingKopecks` and the settlement arithmetic read the same before and after
an erasure. **What goes:** the client's name, the free text that can carry it (`Description`,
`RefundReason`) and the raw provider payload.

**Implementation** is layered in #8697: this ruling (1/3); `Order.Erase` / `Payment.Erase` with their unit
tests (2/3); `ErasePaymentRecordsForClientHandler`, run by `POST /admin/gdpr/erase/{clientId}` right after
`EraseStoredPaymentTokensHandler` and reporting `paymentOrdersErased` / `paymentsErased` beside
`paymentTokensErased` (3/3). The handler reads the client's rows platform-wide (a `PlatformActor`-kind
client has rows in every studio it ever paid in) and **erases only the requesting studio's**. The outbox
decision of row 5 is applied by leaving the log alone: no historic event is rewritten, and the events the
erasure raises (`OrderClientErased`, `PaymentClientErased`) carry a tenant, a row id and a time, nothing else.

### Notifications ruling (#8685)

Answers the open half of the Notifications rows above (AUD-NOTI-004, -005, -007). The owner's answers of
2026-10-26 and 2026-10-29 (agreed in chat, recorded on the issue) are marked **owner**; anything beyond them
is a **proposal** that this document's approving review ratifies or amends — the owner's approving review on
this PR is the ruling. It governs the Notifications module only.

| # | Question | Ruling |
|---|---|---|
| 1 | `NotificationRequest` — erase or anonymise | **Anonymise in place (owner).** The row is a delivery log other records point at; deleting it would also lose the delivery evidence. |
| 2 | The placeholder for `RecipientRef` | **A per-row placeholder, never one shared value (owner).** A shared value collides with `ux_notification_requests_inapp_correlation` (tenant, recipient, correlation key, template; `NULLS NOT DISTINCT`, no status filter), with `ux_notification_requests_pending_correlation` and — for `ActionItem` — with `ux_action_items_recipient_type_subject`, as soon as two recipients of one fan-out (a release note: one in-app row per person, same correlation key) are erased. Proposal for the shape: `erased:<row id>`, the row's own id, so no two rows can ever share it; the code layer verifies that `RecipientRef.TryParse` and the dispatch workers treat it as undeliverable. |
| 3 | `NotificationRequest.Parameters` | **Scrubbed (proposal).** It holds third-party names and free text (`Name`, `Note`: host-facing booking, payment, session-interest and collaboration notifications). On the erasure of the *recipient* the whole `Parameters` is cleared; on the erasure of a *subject* (a CRM client, `ClientDataErased`) the subject's `Name` and `Note` are removed from rows addressed to others, keeping the rest. `RecipientAddress` and `ProviderMessageId` are cleared as in the draft table. Kept: channel, template, status, timestamps, `FailureCode`. |
| 4 | `PushSubscription` | **Erased with the account (owner).** A device endpoint is a live address of a person; it is deleted, not anonymised. |
| 5 | `ActionItem` | **Erased (proposal).** An open or closed to-do addressed to the erased person is nobody else's history; delete, so nothing keyed on the person is left to collide on the unique key. |
| 6 | `TenantNotificationDefaults` | **N/A.** A studio's configuration; no person. |
| 7 | Retention of `notification_requests` | **12 months (owner, 2026-10-29)**, the upper end of the 6–12 recommendation of line 21, swept by a hosted worker in bounded batches. A row older than that is deleted, not anonymised: by then its only use, delivery debugging, is over. |
| 8 | Idempotency and delivery | **The consumer is at-least-once safe (proposal).** `PrivacyRequestCompleted` / `AccountDeletion` is delivered through the outbox (ADR-0015); the handler reads the person's rows fresh and a redelivery finds nothing left. |

**Implementation** is layered in #8685: this ruling (1/3); the `PrivacyRequestCompleted` consumer with its
anonymise/erase methods, integration-tested on PostgreSQL including two recipients of one fan-out (2/3); the
retention sweep and the scrub of rows about an erased client (3/3).

**How layer 3 finds the rows about a client (the author's mechanism, for the owner's review).** A row addressed to a host that names a CRM
client has the host as recipient, and Notifications may not ask CRM or Booking which bookings were the client's. So the four handlers that put
a client's name into `Name` (`booking.host_notified`, `payment.host_received`, `payment.host_refund_owed`, over-settled order) also write
`SubjectClientId`, and `NotificationsClientErasureHandler` (on `ClientDataErased`) scrubs the rows of that tenant that carry it: `Name`
becomes a dash (a template that requires `Name` must still render for a mail in flight), `Note` and the marker are removed. **A limit, stated
once:** rows written before the key existed carry none, so they are not found by the scrub; they leave with the 12-month sweep. The
`SessionInterestRequested` and `CollaborationRecommended` rows name a platform actor, not a CRM client, and are outside `ClientDataErased`.

### Account deletion — gifts, Telegram, the practitioner profile (#12080, DEC-431)

The owner's ruling of 2026-12-04 (chat), for three things an executed account deletion (`PrivacyRequestCompleted`, AccountDeletion) had left
behind. Each module erases its own rows in its own consumer of that signal; every consumer reads the rows fresh, so a redelivery finds nothing
left.

| Module | Aggregate/Entity | Treatment | Where |
|---|---|---|---|
| Telegram | `PlatformTelegramBinding`, `TelegramIdentityBinding` | **Deleted at once**, with the Telegram ids and the display name. A Telegram sign-in then finds no binding, so it cannot reach the deleted account's tombstone. | `TelegramAccountErasureHandler` → `ErasePersonTelegramBindingsHandler` (layer 1) |
| Messenger | `PlatformMessengerBinding`, `MessengerIdentityBinding`, `MessengerLinkCode`, `PractitionerInstagramConnection` | **Deleted at once** (#13761), live or not, in every space: the page-scoped id, the Instagram id and the username. A disconnect while the account lives erases the same ids and names on the row it ends. A space's Page connection is the space's and stays; its access token is cleared when the Page is disconnected. | `MessengerAccountErasureHandler` → `ErasePersonMessengerDataHandler` |
| Memberships | `MembershipGift`, `MembershipPurchase` (a gift) | **The recipient's name and the wish stay while the gift is Issued**, so a paid gift still reaches its recipient. Once it is settled (activated, expired or refunded), the name becomes the neutral word «одержувач» (`MembershipGift.ErasedRecipientName`) and the wish is cleared, on the gift and on its purchase. If the deleted person is the **recipient**, that happens at once. A gift purchase cancelled before any gift was issued loses its words too. Amounts, dates, the plan and the receipts stay. | `MembershipsAccountErasureHandler` (at the deletion), `DeletedBuyerGiftWordsOn{Activated,Expired,Refunded}` and `DeletedBuyerWordsOnGiftPurchaseCancelled` (later, when the buyer's account is not live) (layer 2) |
| Memberships | `TeacherMembershipGift`, `TeacherGiftOrder` (a gift of a teacher's plan, #12603) | The same rule: kept while the gift is Issued, erased once it is activated, expired or refunded, on the gift and on its order. An order that ended with no gift (cancelled, lapsed) loses them too; one still waiting for its money keeps them. A deleted SELLER changes nothing here: the words are the buyer's. | `EraseAccountGiftWordsHandler`, `DeletedBuyerTeacherGiftWords` consumers |
| Memberships (Web) | the gift page `/gift/{code}` | **The buyer is anonymous**: a buyer whose account is deleted is no one's name on the gift, so it reads «Подарунок», with no «від …». | `GiftRedemptionClient` (layer 2) |
| Platform (identity) | the account avatar (`FlowOSUser.AvatarRef`) | **The file is deleted**, not only the reference: from media storage before the tombstone clears the pointer, so a failed delete stays for the redelivery (#12132). A face the person **replaced or removed** while the account lived is deleted from storage as the pointer moves (`PersonAvatarClient`), so no unreferenced earlier face is left for the deletion to miss. | `PlatformAccountErasureHandler` (at the deletion), `PersonAvatarClient.SetAsync` / `ClearAsync` (on replace and remove) |
| Practitioner | `PractitionerProfile` | **Deleted at once.** Erased with the name: the city, the bio, the year practice began, the meeting link, the social links, the audiences, every discipline with its ★/year/credential, and the photos — **the files too**, not only the references. The slug becomes `deleted-<profile id>`, a reserved prefix no new profile takes, so the old address is free. The public page answers with its not-found state. An own discipline whose name another teacher's class uses lives on in that class's own text (`ScheduleSlot.Discipline`), with no author and no credentials. | `PractitionerProfileAccountErasureHandler` → `ErasePractitionerProfileHandler`, files through `IPractitionerPhotoFiles` (layer 3) |

**What this ruling does not cover, stated so nobody reads it as covered:**

- The host's «Подарунки» lists name a gift's buyer from the **space's CRM client record**, not from the account. That record is erased by CRM's
  own step of the deletion (`ErasePersonClientsHandler`, `Client.Erase()`); an erased record has no name to give, and the row reads as an
  unknown client.
- **Avatar files replaced before #12132** are not reached by the deletion or by the replace path: no record names them. They are removed by an
  operator's one-off sweep (#12136), `POST /admin/media/platform-orphans` (platform admin; no screen). It lists every person-scoped (`p.`) file
  in media storage, reads every text, JSON and text-array column of every configured database for a key written anywhere (raw, inside a
  `/media/` URL, in JSON), and treats a file as an orphan only when no row names it and it is older than 15 minutes (an upload writes the file
  before its pointer). The request with no body is a dry run that returns the count and the keys; `{"delete": true, "reason": "…"}` deletes
  them, one operator-audit entry (`platform.media.orphans_delete`) per file with its person as the subject. A database that cannot be read
  fails the sweep before anything is deleted — the columns are listed from `pg_catalog`, so a table the app's role may not read fails the scan
  rather than being skipped. Each audit entry is saved before its file is deleted. The scan runs inside the request and may outlast
  Cloudflare's ~100 s limit, so the call is made from the host against the container's port, not through the public URL. On production it
  runs only on the owner's word, after a dry run.
- The erased recipient word is Ukrainian in every interface language, like `StudentProfile.ErasedDisplayName`.
