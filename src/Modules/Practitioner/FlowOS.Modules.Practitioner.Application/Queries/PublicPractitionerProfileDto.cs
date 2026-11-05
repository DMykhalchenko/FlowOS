// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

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
    IReadOnlyList<SocialLinkDto>? SocialLinks = null,
    // #7572 (DEC-311 item 5, D36-K-P1) — the three facts of the public head, which the catalog card shows
    // from the same source (the card is the head of /p, not a second set of fields). City and the year the
    // practitioner began are self-declared and optional; null means "not said", never "unknown".
    // FollowerCount is a count of FollowEdge without names (INV-PRIV-003) and is composed by the Web layer —
    // this module does not reference Relationships — so it is 0 until that composition fills it.
    string? City = null,
    int? PracticeSinceYear = null,
    int FollowerCount = 0,
    // #8387 (D13-P1) — the photo the practitioner chose as the main one; the hero of /p opens on it.
    // Null falls back to the first gallery photo, then to no photo at all.
    string? DefaultGalleryRef = null,
    // «Для кого» (D49-D6, #9311): catalogue keys of the audiences, as the teacher set them (only the neutral ones can be stored).
    IReadOnlyList<string>? Audiences = null)
{
    // Whole years of practice as of `currentYear` (a same-year start is 0, which the head renders as a
    // fresh start rather than «0 років»); null when the practitioner never said.
    public int? YearsOfPractice(int currentYear)
        => PracticeSinceYear is int since ? new PracticeSince(since).YearsAsOf(currentYear) : null;

    // #5806 — DisplayName is guarded against NEW email-shaped writes (#5737), but this DTO is the
    // anonymous-visitor read (/practitioners directory row via SearchPractitionersQuery, /p/{slug}
    // hero here), so a row written before that guard existed still needs sanitizing at this boundary.
    public static PublicPractitionerProfileDto From(PractitionerProfile profile) => new(
        profile.Id.Value,
        profile.ActorId.Value,
        PublicDisplayName.Sanitize(profile.DisplayName),
        profile.Slug.Value,
        profile.Disciplines.Select(DisciplineDto.From).ToList(),
        profile.Gallery.Select(g => g.Key).ToList(),
        profile.Bio?.Text,
        profile.SocialLinks.Select(l => new SocialLinkDto(l.Network.ToString(), l.Url)).ToList(),
        profile.Location?.City,
        profile.PracticeSince?.Year,
        DefaultGalleryRef: profile.DefaultGalleryItem?.Key,
        Audiences: profile.Audiences.ToList());
}
