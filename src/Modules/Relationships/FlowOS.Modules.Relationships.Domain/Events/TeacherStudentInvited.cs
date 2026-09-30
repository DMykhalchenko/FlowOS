// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

// No invitee name or contact: outbox payloads are persisted, and that is personal data.
public sealed record TeacherStudentInvited(
    TeacherStudentInvitationId InvitationId,
    PlatformActorId TeacherId,
    DateTimeOffset ExpiresAt,
    DateTimeOffset OccurredAtUtc);
