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
    // #5505 — which side ended it. The consumer that unlinks the studio's roster row does the same thing
    // either way, but the two are different events with the same name (a teacher leaving mid-season, and a
    // studio letting one go), and nothing else records which happened.
    CollaborationPartyRole EndedBy,
    DateTimeOffset OccurredAt);
