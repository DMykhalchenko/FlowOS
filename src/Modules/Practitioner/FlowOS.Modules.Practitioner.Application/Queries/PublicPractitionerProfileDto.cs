// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record PublicPractitionerProfileDto(
    Guid Id,
    Guid ActorId,
    string DisplayName,
    string Slug,
    IReadOnlyList<DisciplineDto> Disciplines,
    IReadOnlyList<string> GalleryRefs,
    // The practitioner's «Про себе» bio (#2773) — the one field a bio exists FOR: read by a prospective
    // student on the public profile. Null when unset.
    string? Bio)
{
    public static PublicPractitionerProfileDto From(PractitionerProfile profile) => new(
        profile.Id.Value,
        profile.ActorId.Value,
        profile.DisplayName,
        profile.Slug.Value,
        profile.Disciplines.Select(d => new DisciplineDto(d.Name, d.Category, d.Element.ToString())).ToList(),
        profile.Gallery.Select(g => g.Key).ToList(),
        profile.Bio?.Text);
}
