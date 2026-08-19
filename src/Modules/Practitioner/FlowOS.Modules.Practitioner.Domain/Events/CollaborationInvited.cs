// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Domain.Events;

public sealed record CollaborationInvited(
    CollaborationId CollaborationId,
    TenantId TenantId,
    PlatformActorId PractitionerActorId,
    PractitionerProfileId ProfileId,
    DateTimeOffset OccurredAt);
