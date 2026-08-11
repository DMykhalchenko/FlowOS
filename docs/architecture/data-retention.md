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
- Notification logs: 6-12 months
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
  `AdminAuditLog`: that table is keyed by `TenantId`, and a platform-scoped action has no honest tenant
  to write there.
- **`PrivacyRequestCompleted` / `PrivacyRequestRejected`** reach the outbox. No subscriber is registered
  yet — telling the person automatically is a consumer nobody has written.

### The deadline

GDPR Art. 12(3) — "without undue delay and in any event within one month". The operator queue derives a
request's age from `RequestedAtUtc` at render and marks it overdue past **30 days**. The threshold is
deliberately not stored: a deadline recomputed from the request date cannot drift out of sync with it,
and the policy can be amended without a migration.

### The open ruling — erase vs anonymise, per module

**This is the blocking prerequisite for any automated erasure, and it does not exist yet.** Deleting a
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
| CRM | `Client` | Anonymise | Existing `Erase()` precedent: clears name/email/phone/`LinkedActorId`, sets `IsErased`, blocks further edits. **Gap found: `PrivateNote` is not cleared today** — needs closing before this can be relied on. |
| CRM | `ClientInvitation` | Erase (or null the FK/token) | No third-party meaning; token has no residual value once expired/accepted. |
| Booking | `Booking` | Anonymise | Also the studio's capacity/operating record — cancellation frees a seat for someone else. Replace `ClientId` with the sentinel; keep `SlotId`/`Status`/timestamps/`CancellationReasonCode`. Clear the nullable `MembershipId` link too. |
| Booking | `WaitlistEntry` | Anonymise | `Position`/`PromotedForBookingId` are load-bearing for other queued people. Replace `ClientId` with the sentinel; keep everything else. |
| Attendance | `ParticipantPart` (on `ActOccurrence`) | Anonymise | A sealed occurrence is joint history for every co-participant; `Subject`/`RecordedBy` feed other people's trust-edge provenance. Replace both with the sentinel (never null — role/single-occupancy invariants need *a* subject present); keep `Role`/`Fulfilment`/`CommitKind`/`Evidence`/occurrence status. |
| Attendance | `IssuedTrustSignal` | Anonymise | One participant's opinion of another — exactly the "erasing rewrites someone else's history" case. Replace whichever end (`Signaller` or `Subject`) is the erasure subject; the other party's received signal is their own history and stays real. |
| Attendance | `AttendanceRecord` (legacy) | Follows Booking | Holds no independent PII — only `BookingId`. Cascades from the Booking ruling above. |
| Payments | `Order` | Anonymise, retain ledger | Accounting-relevant (tax reporting on revenue). Replace `ClientId` with the sentinel, scrub free-text `Description`; keep `AmountDueKopecks`, `SettlementLine`s, timestamps. |
| Payments | `Payment` | Anonymise, retain ledger | Same legal basis (financial-record retention). Clear `ClientDisplayName`, redact `CallbackData` (may carry provider/card metadata); keep amounts/status/provider/timestamps/`RefundReason`/`FailureCode`, `ClientId` → sentinel. |
| Payments | `StoredPaymentMethod` | Already ships (precedent) | `EraseToken()` clears the charge-capable `ProviderToken` and revokes, while keeping `TokenHash`/`Display`/timestamps as an audit trail. This is the model the rest of the table follows. |
| Notifications | `NotificationRequest` | Anonymise | Holds no raw contact info already (`RecipientRef` is an internal pointer) — only the pointer re-identifies. Replace `RecipientRef` with the sentinel, clear `ProviderMessageId` (provider-side correlator); keep channel/template/status/timestamps/`FailureCode` for delivery debugging. |
| Notifications | `NotificationPreference` / `PlatformNotificationPreference` / `PlatformQuietHours` / `PlatformDigestPreference` | Erase | Live configuration, not shared history — nothing else depends on it surviving. |
| Gamification | `PointTransaction`, `RewardGrant`, `Achievement` | Anonymise (erase also defensible) | No cross-person dependency found — every row is single-actor (the client's own ledger), unlike the trust signals above, which actually live in Attendance's `IssuedTrustSignal`, not here. Anonymise only if tenant-level aggregate analytics (total points issued, achievement counts) rely on historical rows surviving; otherwise straight erase is equally correct. **Owner should pick one** — this is the one row in the table without a forcing reason either way. |
| Gamification | `Reward` / `AchievementType` | N/A | Tenant-defined catalog, not personal data. |

**Open questions for the owner, not yet resolved by this survey:**
1. Approve (or amend) the sentinel-identity design above — it's the one piece every module's anonymise treatment depends on.
2. Gamification: anonymise or straight-erase (see row above) — no technical forcing reason either way, it's a product/analytics call.
3. `FollowEdge`/`FollowBlock` (Relationships) were not individually verified — confirm they follow `TeacherStudentEdge`'s shape before relying on this table for them.
4. Close the `Client.Erase()` gap (`PrivateNote` not cleared) as part of implementation, not this ruling.

**Once approved:** file the follow-up implementation issue (per this issue's DoD — only after the ruling exists), scoped to building the shared sentinel identity first, then per-module anonymise/erase methods following the `Client.Erase()` / `StoredPaymentMethod.EraseToken()` shape.
