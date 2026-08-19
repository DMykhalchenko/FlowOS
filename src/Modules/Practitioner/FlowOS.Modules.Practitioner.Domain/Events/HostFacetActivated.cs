// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.HostFacet;

namespace FlowOS.Modules.Practitioner.Domain.Events;

public sealed record HostFacetActivated(
    HostFacetActivationId ActivationId,
    PlatformActorId HostActorId,
    GeoCoordinates? Location,
    DateTimeOffset OccurredAt);
