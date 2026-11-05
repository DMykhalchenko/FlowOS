// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record PractitionerProfileDto(
    Guid Id,
    Guid ActorId,
    string DisplayName,
    string Slug,
    string Status,
    IReadOnlyList<DisciplineDto> Disciplines,
    IReadOnlyList<string> GalleryRefs,
    string? Location,
    string? Bio,
    DateTimeOffset CreatedAtUtc,
    // #2818 — trailing + defaulted so the many positional test fakes need no change; From sets it.
    int? PracticeSinceYear = null,
    // #3310 — which gallery ref the practitioner designated as their default (null = undesignated, the
    // drum then opens on its middle tile). Same trailing-and-defaulted reason as PracticeSinceYear.
    string? DefaultGalleryRef = null,
    // #5514 — what the «Соцмережі» category pre-fills its seven rows from. Same trailing-and-defaulted
    // reason as the two fields above.
    IReadOnlyList<SocialLinkDto>? SocialLinks = null,
    // #6311 — the teacher's own cancellation window for a venue-less booking. Trailing-and-defaulted like
    // the fields above, so positional test fakes need no change.
    int CancellationWindowHours = PractitionerProfile.DefaultCancellationWindowHours,
    // «Для кого» (D49-D6, #9311): catalogue keys.
    IReadOnlyList<string>? Audiences = null)
{
    public static PractitionerProfileDto From(PractitionerProfile profile) => new(
        profile.Id.Value,
        profile.ActorId.Value,
        profile.DisplayName,
        profile.Slug.Value,
        profile.Status.ToString(),
        profile.Disciplines.Select(DisciplineDto.From).ToList(),
        profile.Gallery.Select(g => g.Key).ToList(),
        profile.Location?.City,
        profile.Bio?.Text,
        profile.CreatedAtUtc,
        profile.PracticeSince?.Year,
        profile.DefaultGalleryItem?.Key,
        profile.SocialLinks.Select(l => new SocialLinkDto(l.Network.ToString(), l.Url)).ToList(),
        profile.CancellationWindowHours,
        profile.Audiences.ToList());
}

// IsMain / SinceYear / Credential are what the teacher wrote about the discipline (D49-D11) and are public on /p;
// trailing-and-defaulted so positional fakes need no change.
public sealed record DisciplineDto(
    string Name, string Category, string Element,
    bool IsMain = false, int? SinceYear = null, string? Credential = null, bool IsOwn = false)
{
    public static DisciplineDto From(PractitionerDiscipline d) =>
        new(d.Name, d.Category, d.Element.ToString(), d.IsMain, d.SinceYear, d.Credential, d.IsOwn);
}

// #5514 — `Network` is the SocialNetwork member NAME, not its ordinal, for the same reason the column is:
// the canon order this list arrives in may gain a member without renumbering what is already stored.
public sealed record SocialLinkDto(string Network, string Url);
