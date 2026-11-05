// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Domain.Events;

// The credential text is deliberately not carried: only whether there is one.
public sealed record PractitionerDisciplineDetailSet(
    PlatformActorId ActorId,
    PractitionerProfileId ProfileId,
    string DisciplineName,
    bool IsMain,
    int? SinceYear,
    bool HasCredential,
    DateTimeOffset OccurredAt);
