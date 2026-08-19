// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

public sealed record PartNotFulfilled(
    ActOccurrenceId OccurrenceId,
    ActRole Role,
    TrustSubjectRef? Subject,
    DateTimeOffset OccurredAtUtc);
