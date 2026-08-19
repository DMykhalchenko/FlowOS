// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;

namespace FlowOS.Modules.Practitioner.Domain.Events;

public sealed record PorukaGranted(
    CollaborationId CollaborationId,
    TenantId TenantId,
    PlatformActorId PractitionerActorId,
    bool IsEmergingTalent,
    DateTimeOffset OccurredAt);
