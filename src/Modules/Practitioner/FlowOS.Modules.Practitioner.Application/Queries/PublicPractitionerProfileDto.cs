// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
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
    string? Bio,
    // #5514 — the practitioner's own accounts elsewhere, already in canon render order (the aggregate
    // holds them sorted), each an absolute URL the page links without parsing. Trailing + defaulted for
    // the same reason PractitionerProfileDto's own late fields are: the positional test fakes stay valid.
    // Null and empty mean the same thing to the page — the region is absent either way.
    IReadOnlyList<SocialLinkDto>? SocialLinks = null)
{
    // #5806 — DisplayName is guarded against NEW email-shaped writes (#5737), but this DTO is the
    // anonymous-visitor read (/practitioners directory row via SearchPractitionersQuery, /p/{slug}
    // hero here), so a row written before that guard existed still needs sanitizing at this boundary.
    public static PublicPractitionerProfileDto From(PractitionerProfile profile) => new(
        profile.Id.Value,
        profile.ActorId.Value,
        PublicDisplayName.Sanitize(profile.DisplayName),
        profile.Slug.Value,
        profile.Disciplines.Select(d => new DisciplineDto(d.Name, d.Category, d.Element.ToString())).ToList(),
        profile.Gallery.Select(g => g.Key).ToList(),
        profile.Bio?.Text,
        profile.SocialLinks.Select(l => new SocialLinkDto(l.Network.ToString(), l.Url)).ToList());
}
