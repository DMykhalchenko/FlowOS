// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.Aggregates;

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
    string? DefaultGalleryRef = null)
{
    public static PractitionerProfileDto From(PractitionerProfile profile) => new(
        profile.Id.Value,
        profile.ActorId.Value,
        profile.DisplayName,
        profile.Slug.Value,
        profile.Status.ToString(),
        profile.Disciplines
            .Select(d => new DisciplineDto(d.Name, d.Category, d.Element.ToString()))
            .ToList(),
        profile.Gallery.Select(g => g.Key).ToList(),
        profile.Location?.City,
        profile.Bio?.Text,
        profile.CreatedAtUtc,
        profile.PracticeSince?.Year,
        profile.DefaultGalleryItem?.Key);
}

public sealed record DisciplineDto(string Name, string Category, string Element);
