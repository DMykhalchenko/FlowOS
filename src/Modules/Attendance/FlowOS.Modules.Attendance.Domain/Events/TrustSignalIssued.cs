using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

// The tenant→platform seam event (DEC-044). No TenantId — opaque refs only (DEC-022/029).
// Attendance emits; M6 Practitioner ledger receives via AppendActEntry.
// The two DbContexts are never ORM-joined (critical seam invariant).
public sealed record TrustSignalIssued(
    Guid OccurrenceCorrelationId,
    TrustSubjectRef Signaller,
    TrustSubjectRef Subject,
    ActRole EdgeKind,
    DateTimeOffset OccurredAtUtc);
