// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.HostFacet;

namespace FlowOS.Modules.Practitioner.Domain.Events;

// Raised when ≥2 distinct confirmers have recorded presence (RES-010).
public sealed record HostFacetPresenceConfirmed(
    HostFacetActivationId ActivationId,
    PlatformActorId HostActorId,
    DateTimeOffset OccurredAt);
