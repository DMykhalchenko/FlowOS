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
