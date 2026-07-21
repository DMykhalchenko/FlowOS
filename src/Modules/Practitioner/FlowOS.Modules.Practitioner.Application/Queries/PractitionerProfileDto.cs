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
    int? PracticeSinceYear = null)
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
        profile.PracticeSince?.Year);
}

public sealed record DisciplineDto(string Name, string Category, string Element);
