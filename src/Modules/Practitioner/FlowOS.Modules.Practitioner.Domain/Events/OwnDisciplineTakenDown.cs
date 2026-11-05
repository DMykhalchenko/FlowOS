// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Domain.Events;

// A platform administrator took an own discipline off a teacher's profile (D49-D7a: moderation is after the fact).
// The teacher learns of it from this event, with the reason; the teacher cannot restore it, only add another.
// OperatorId is the platform operator who did it: the operator audit trail is written from this event (ADR-0022, like the suspend).
public sealed record OwnDisciplineTakenDown(
    PlatformActorId ActorId,
    PractitionerProfileId ProfileId,
    string DisciplineName,
    string Reason,
    DateTimeOffset OccurredAt,
    PlatformActorId? OperatorId = null);
