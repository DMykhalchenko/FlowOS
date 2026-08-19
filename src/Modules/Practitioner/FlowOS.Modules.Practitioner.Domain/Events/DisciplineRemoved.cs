// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Domain.Events;

public sealed record DisciplineRemoved(
    PlatformActorId ActorId,
    PractitionerProfileId ProfileId,
    PractitionerDiscipline Discipline,
    DateTimeOffset OccurredAt);
