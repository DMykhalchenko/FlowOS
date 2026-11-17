// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
namespace FlowOS.Modules.Platform.Domain.Places;

public sealed record PlaceUnderNameLineUpdated(
    TenantId TenantId,
    IReadOnlyList<string> Keys,
    string Actor,
    DateTimeOffset OccurredAt);
