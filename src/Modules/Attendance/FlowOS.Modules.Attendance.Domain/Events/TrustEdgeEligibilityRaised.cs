// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

// Raised per nature-matched edge at seal. EdgeKind = the role of the higher-order subject:
// Teacher → knowledge edge; Host → space edge. Enables IssueTrustSignal for participants.
public sealed record TrustEdgeEligibilityRaised(
    ActOccurrenceId OccurrenceId,
    TrustSubjectRef From,
    TrustSubjectRef To,
    ActRole EdgeKind);
