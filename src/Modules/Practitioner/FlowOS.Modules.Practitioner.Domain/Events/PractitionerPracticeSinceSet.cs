// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Domain.Events;

// #2818 — the practitioner set the year they began practising (the Discover hero's «N років практики»).
public sealed record PractitionerPracticeSinceSet(
    PlatformActorId ActorId,
    PractitionerProfileId ProfileId,
    int Year,
    DateTimeOffset OccurredAt);
