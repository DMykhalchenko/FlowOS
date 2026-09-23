// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Domain.Events;

// #5975, action A / DEC-137 §4 — this module's step of the orchestrated account merge (#6090): the
// retired account's profile is re-pointed onto the survivor. ActorId is the NEW (survivor) owner, since
// that is what every other event on this aggregate means by ActorId; PreviousActorId is carried so a
// consumer can still tell whose record this used to be.
public sealed record PractitionerProfileMovedOnMerge(
    PlatformActorId ActorId,
    PractitionerProfileId ProfileId,
    PlatformActorId PreviousActorId,
    DateTimeOffset OccurredAt);
