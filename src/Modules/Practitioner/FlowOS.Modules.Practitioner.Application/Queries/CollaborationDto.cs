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
    string? TenantSlug = null)
{
    public static CollaborationDto From(StudioCollaboration collaboration) =>
        new(collaboration.Id.Value,
            collaboration.TenantId.Value,
            collaboration.PractitionerActorId.Value,
            collaboration.ProfileId.Value,
            collaboration.Status.ToString(),
            collaboration.PorukaGranted);
}
