// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
namespace FlowOS.Modules.Platform.Domain.Places;

public sealed record PlaceNearbyUpdated(
    TenantId TenantId,
    IReadOnlyList<PlaceNearbyKind> Kinds,
    string Actor,
    DateTimeOffset OccurredAt);
