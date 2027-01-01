// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

// DEC-390 (#9161) — the conductor or the studio owner flipped a person's presence on a SEALED roster inside the correction
// window. Only a person who has not answered about the class can be flipped (#14053); the trust edges the close wrote stay as history.
// PartId is the attendance a visit was drawn for (empty on an event written before it was carried). Unlike PresenceDisputed it is not
// about the person's own word: that case is locked.
public sealed record OccurrencePresenceCorrected(
    ActOccurrenceId OccurrenceId,
    TenantId? TenantId,
    ActRole Role,
    TrustSubjectRef Subject,
    TrustSubjectRef CorrectedBy,
    PartFulfilment Was,
    PartFulfilment Now,
    DateTimeOffset OccurredAtUtc,
    Guid PartId = default);
