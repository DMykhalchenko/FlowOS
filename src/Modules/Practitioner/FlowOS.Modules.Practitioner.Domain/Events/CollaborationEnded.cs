// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;

namespace FlowOS.Modules.Practitioner.Domain.Events;

public sealed record CollaborationEnded(
    CollaborationId CollaborationId,
    TenantId TenantId,
    PlatformActorId PractitionerActorId,
    string ReasonCode,
    DateTimeOffset OccurredAt);
