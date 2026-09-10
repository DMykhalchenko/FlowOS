// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.Collaborations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record CollaborationDto(
    Guid Id,
    Guid TenantId,
    Guid PractitionerActorId,
    Guid ProfileId,
    string Status,
    bool PorukaGranted,
    string? TenantName = null,
    // #4087 — the studio's public address (`/s/{slug}`), joined the same way TenantName is: this DTO
    // has no route target without it, and the public "Where I teach" list needs one per row.
    string? TenantSlug = null,
    // #5544 — which side sent the invitation. The practitioner's page needs it to render an Invited row
    // correctly: the addressee is offered Accept/Decline and the initiator is offered Withdraw, and the
    // status alone cannot say which of the two this viewer is. Unknown for a row invited before the field
    // existed — such a row keeps the old both-buttons rendering, matching what the aggregate still allows.
    CollaborationPartyRole InitiatedBy = CollaborationPartyRole.Unknown,
    // #5544 — which side paused it, so a Paused row offers Resume only to that side. Unknown on any row
    // that is not paused, and on one paused before the field existed (which keeps the old rendering).
    CollaborationPartyRole PausedBy = CollaborationPartyRole.Unknown)
{
    public static CollaborationDto From(StudioCollaboration collaboration) =>
        new(collaboration.Id.Value,
            collaboration.TenantId.Value,
            collaboration.PractitionerActorId.Value,
            collaboration.ProfileId.Value,
            collaboration.Status.ToString(),
            collaboration.PorukaGranted,
            InitiatedBy: collaboration.InitiatedBy,
            PausedBy: collaboration.PausedBy);
}
