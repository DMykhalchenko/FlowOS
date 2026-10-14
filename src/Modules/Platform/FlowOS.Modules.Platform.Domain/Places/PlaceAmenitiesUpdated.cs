// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Domain.Places;

public sealed record PlaceAmenitiesUpdated(
    TenantId TenantId,
    IReadOnlyList<string> AmenityKeys,
    int OwnAmenityCount,
    string Actor,
    DateTimeOffset OccurredAt);
