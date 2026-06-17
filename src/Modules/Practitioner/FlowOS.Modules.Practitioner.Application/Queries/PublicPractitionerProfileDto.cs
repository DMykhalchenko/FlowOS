using FlowOS.Modules.Practitioner.Domain.Aggregates;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record PublicPractitionerProfileDto(
    Guid Id,
    string DisplayName,
    string Slug,
    IReadOnlyList<DisciplineDto> Disciplines,
    TrustLedgerSummaryDto? Trust)
{
    public static PublicPractitionerProfileDto From(
        PractitionerProfile profile,
        TrustLedgerSummaryDto? trust) => new(
        profile.Id.Value,
        profile.DisplayName,
        profile.Slug.Value,
        profile.Disciplines.Select(d => new DisciplineDto(d.Name, d.Category, d.Element.ToString())).ToList(),
        trust);
}
