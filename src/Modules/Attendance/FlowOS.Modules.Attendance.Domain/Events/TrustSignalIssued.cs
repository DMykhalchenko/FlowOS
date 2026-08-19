// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

// The tenant→platform seam event (DEC-044). No TenantId — opaque refs only (DEC-022/029).
// Attendance emits; M6 Practitioner ledger receives via AppendActEntry.
// The two DbContexts are never ORM-joined (critical seam invariant).
// Carries TrustSentiment (direction), NOT a TrustActType — pricing vocabulary stays in the platform
// context; the seam consumer maps (EdgeKind, Sentiment) → act-type. No TenantId, opaque refs only.
public sealed record TrustSignalIssued(
    Guid OccurrenceCorrelationId,
    TrustSubjectRef Signaller,
    TrustSubjectRef Subject,
    ActRole EdgeKind,
    TrustSentiment Sentiment,
    DateTimeOffset OccurredAtUtc);
