// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

/// <summary>
/// The space or teacher a «Шукаю» form belongs to (board SeekForm): the head of the page, the chips of «Що», and what the request
/// carries — a space's link gives the space as the hint and its city and district as the place (the form has no «Де», the space is
/// it); a teacher's link gives the teacher as the addressee, and no area line (board SeekFormTeacher heads it with what they teach).
/// </summary>
internal sealed record SeekFormTarget(
    SeekTargetKind Kind,
    string Slug,
    string Name,
    string? AreaLine,
    string? LogoRef,
    TenantId? Space,
    PlatformActorId? Teacher,
    SeekPlace? Place,
    IReadOnlyList<SeekDisciplineChip> Disciplines)
{
    public string Path => SeekRoutes.PathOf(Kind, Slug);

    public string Initials => string.Concat(Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpperInvariant(w[0])));
}
