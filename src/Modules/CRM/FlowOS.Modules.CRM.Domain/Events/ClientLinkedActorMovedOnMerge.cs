// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Domain.Events;

// #5975, action A / DEC-137 §4 — this module's step of the orchestrated account merge (#6091):
// linked_actor_id re-points from the retired account onto the survivor. ActorId is the NEW
// (survivor) owner; PreviousActorId is carried so a consumer can still tell whose link this was.
public sealed record ClientLinkedActorMovedOnMerge(
    TenantId TenantId,
    ClientId ClientId,
    PlatformActorId ActorId,
    PlatformActorId PreviousActorId,
    DateTimeOffset OccurredAt);
