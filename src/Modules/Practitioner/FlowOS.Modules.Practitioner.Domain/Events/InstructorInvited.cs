// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Invitations;

namespace FlowOS.Modules.Practitioner.Domain.Events;

// Raised on the first issue and on every repeat: a repeat replaces the token, so the previous link is dead.
public sealed record InstructorInvited(
    TenantId TenantId,
    InstructorInvitationId InvitationId,
    Guid TargetStudioInstructorId,
    DateTimeOffset ExpiresAt,
    DateTimeOffset OccurredAt);
