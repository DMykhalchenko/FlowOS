// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Mastery;

namespace FlowOS.Modules.Practitioner.Domain.Events;

public sealed record DisciplineMasteryIncremented(
    PlatformActorId ActorId,
    string DisciplineName,
    int Units,
    MasteryOccurrenceRef OccurrenceRef,
    DateTimeOffset OccurredAt);
