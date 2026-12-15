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
    CollaborationPartyRole PausedBy = CollaborationPartyRole.Unknown,
    // #5544 — the practitioner's display name, joined the way TenantName is for the mirror direction.
    // The studio's pending-requests surface has no roster row to take a name from: a person asking for
    // space is by definition not on the roster yet, and a request row showing a raw actor id is not a
    // request anyone can act on.
    string? PractitionerName = null,
    // #5609 — when it was sent, for the sender's own "sent 14 September" line (find-space tile). See
    // StudioCollaboration.InvitedAt for the backfill note on rows invited before this field existed.
    DateTimeOffset InvitedAt = default,
    // #6756 — the studio's logo (Tenant.LogoRef: an opaque media key, never a URL), joined the same way
    // TenantName is, so the public «Студії» row can draw the studio's mark.
    string? TenantLogoRef = null,
    // #9444 — the disciplines the space welcomes (the cell «Практики»), composed by TenantId in the Web client the way TenantName is,
    // for the «Напрями» row of the collaboration sheet (board CollaborationSheet). Empty when the space has declared none.
    IReadOnlyList<string>? TenantDisciplines = null,
    // #9801 — when it became Active and when it was last paused (null while not paused), for the date in the sheet's caption
    // (boards CollaborationSheet, CollaborationPausedSheet). Null on a row that predates the fields: the caption then has no date.
    DateTimeOffset? ActivatedAt = null,
    DateTimeOffset? PausedAt = null)
{
    public static CollaborationDto From(StudioCollaboration collaboration) =>
        new(collaboration.Id.Value,
            collaboration.TenantId.Value,
            collaboration.PractitionerActorId.Value,
            collaboration.ProfileId.Value,
            collaboration.Status.ToString(),
            collaboration.PorukaGranted,
            InitiatedBy: collaboration.InitiatedBy,
            PausedBy: collaboration.PausedBy,
            InvitedAt: collaboration.InvitedAt,
            ActivatedAt: collaboration.ActivatedAt,
            PausedAt: collaboration.PausedAt);
}
