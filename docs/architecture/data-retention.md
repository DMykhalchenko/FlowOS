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
