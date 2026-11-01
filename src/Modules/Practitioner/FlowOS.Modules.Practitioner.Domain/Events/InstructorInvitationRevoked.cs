// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Invitations;

namespace FlowOS.Modules.Practitioner.Domain.Events;

public sealed record InstructorInvitationRevoked(
    TenantId TenantId,
    InstructorInvitationId InvitationId,
    Guid TargetStudioInstructorId,
    DateTimeOffset OccurredAt);
