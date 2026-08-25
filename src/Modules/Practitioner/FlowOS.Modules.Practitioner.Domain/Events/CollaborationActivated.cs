// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;

namespace FlowOS.Modules.Practitioner.Domain.Events;

// #4456 — TargetStudioInstructorId is opaque payload: Practitioner must not reference Scheduling's
// StudioInstructorId value object, so it travels as a raw Guid from InviteCollaborationCommand through
// to this event. Null (the common case) means the invite named no existing placeholder to claim; the
// Web-layer outbox consumer (the composition root) resolves and validates it against Scheduling.
public sealed record CollaborationActivated(
    CollaborationId CollaborationId,
    TenantId TenantId,
    PlatformActorId PractitionerActorId,
    Guid? TargetStudioInstructorId,
    DateTimeOffset OccurredAt);
