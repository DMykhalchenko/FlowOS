// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

// #3241 — a walk-in present part the host added by mistake, hard-removed pre-seal. The part was never
// expected (a walk-in has no booking behind it), so unlike a Booked part it leaves no NotFulfilled trace:
// it simply ceases to exist. RemovedBy carries the acting host for the audit trail, mirroring the
// recordedBy on ParticipantMarkedPresent.
public sealed record WalkInPartRemoved(
    ActOccurrenceId OccurrenceId,
    TrustSubjectRef Subject,
    TrustSubjectRef RemovedBy,
    DateTimeOffset OccurredAtUtc);
