// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Domain.Events;

// OperatorId is the platform operator who suspended it (#5971) — distinct from ActorId, which is the
// practitioner it happened TO. Null when no operator did (system moderation, tests); the operator audit
// bridge in Web skips a null rather than attribute the suspension to no one.
public sealed record PractitionerProfileSuspended(
    PlatformActorId ActorId,
    PractitionerProfileId ProfileId,
    string ReasonCode,
    DateTimeOffset OccurredAt,
    PlatformActorId? OperatorId = null);
