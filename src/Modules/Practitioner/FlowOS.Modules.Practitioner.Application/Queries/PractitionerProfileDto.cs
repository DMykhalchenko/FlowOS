using FlowOS.Modules.Practitioner.Domain.Aggregates;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record PractitionerProfileDto(
    Guid Id,
    Guid ActorId,
    string DisplayName,
    string Slug,
    string Status,
    string? AvatarRef,
    IReadOnlyList<DisciplineDto> Disciplines,
    IReadOnlyList<string> GalleryRefs,
    string? Location,
    DateTimeOffset CreatedAtUtc)
{
    public static PractitionerProfileDto From(PractitionerProfile profile) => new(
        profile.Id.Value,
        profile.ActorId.Value,
        profile.DisplayName,
        profile.Slug.Value,
        profile.Status.ToString(),
        profile.Avatar?.Key,
        profile.Disciplines
            .Select(d => new DisciplineDto(d.Name, d.Category, d.Element.ToString()))
            .ToList(),
        profile.Gallery.Select(g => g.Key).ToList(),
        profile.Location?.City,
        profile.CreatedAtUtc);
}

public sealed record DisciplineDto(string Name, string Category, string Element);
