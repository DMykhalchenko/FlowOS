// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Domain.Events;

// #12075 — the exit from Suspended. OperatorId is the platform operator who reinstated it, as on PractitionerProfileSuspended; null when no
// operator did, and the operator audit bridge then skips it rather than attribute the change to no one.
public sealed record PractitionerProfileReinstated(
    PlatformActorId ActorId,
    PractitionerProfileId ProfileId,
    DateTimeOffset OccurredAt,
    PlatformActorId? OperatorId = null);
