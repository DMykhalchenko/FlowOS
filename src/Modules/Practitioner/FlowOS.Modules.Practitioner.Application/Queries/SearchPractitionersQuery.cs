// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record SearchPractitionersQuery(
    IReadOnlyList<string>? DisciplineNames,
    string? ElementCluster,
    int PageSize = 20,
    int PageOffset = 0,
    // #3888 — narrows results to this exact profile set when non-null (the catalog's location filter,
    // resolved by the Web layer to "profiles with an active collaboration in the chosen locality" before
    // this query runs). An empty (non-null, zero-length) list is a real "no matches", not "no filter" —
    // the caller is expected to short-circuit before calling when it already knows the list is empty.
    IReadOnlyList<PractitionerProfileId>? ProfileIdAllowList = null,
    // #6675 — the directory's name search: case-insensitive substring of the display name, applied in
    // memory by the repository next to the discipline filter. null/blank = no name filter.
    string? NameContains = null);

public sealed record PractitionerSearchResultReadModel(
    Guid ProfileId,
    string DisplayName,
    string ProfileSlug,
    IReadOnlyList<DisciplineSearchItemDto> Disciplines,
    // #5455 — the person the avatar is resolved against (IPersonAvatarClient, keyed by actor id, same
    // seam PractitionerPublicProfilePage already uses). Not the profile id: a person's face is a
    // platform-level fact, not a practitioner-profile one.
    Guid ActorId,
    // #7572 — the same two self-declared head facts PublicPractitionerProfileDto carries, so a catalog card
    // reads what the head of /p reads. Trailing and defaulted: the positional test fakes stay valid.
    string? City = null,
    int? PracticeSinceYear = null,
    // #9108 — the card cover's main photo: the same pick the /p hero makes (the default gallery photo when it is
    // still in the gallery, else the first one). Null = no photo, the cover is the discipline aura (DEC-177).
    string? MainPhotoRef = null,
    // D52-G1, DEC-424: the point the card's strip (1.91:1) is cropped around; the centre when the practitioner never moved it.
    double CoverFocusX = 0.5,
    double CoverFocusY = 0.5);

public sealed record DisciplineSearchItemDto(string Name, string Element);

public sealed class SearchPractitionersHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public SearchPractitionersHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<PractitionerSearchResultReadModel>> HandleAsync(
        SearchPractitionersQuery query,
        CancellationToken cancellationToken)
    {
        var profiles = await _repository
            .SearchAsync(query.DisciplineNames, query.ElementCluster,
                         query.PageOffset, query.PageSize, cancellationToken, query.ProfileIdAllowList, query.NameContains)
            .ConfigureAwait(false);

        // #5806 — this is the /practitioners directory row, an anonymous-visitor read: a row written
        // before #5737's write-side guard existed still needs sanitizing at this boundary.
        // D49-D3 — the teacher's ★ (up to three) come first on the card, as on /p; OrderBy is stable, so the rest keep their order.
        return profiles
            .Select(p => new PractitionerSearchResultReadModel(
                p.Id.Value,
                PublicDisplayName.Sanitize(p.DisplayName),
                p.Slug.Value,
                p.Disciplines
                    .Where(d => !d.IsOwn)
                    .OrderByDescending(d => d.IsMain)
                    .Select(d => new DisciplineSearchItemDto(d.Name, d.Element.ToString()))
                    .ToList(),
                p.ActorId.Value,
                p.Location?.City,
                p.PracticeSince?.Year,
                MainPhotoOf(p),
                p.CoverFocusX,
                p.CoverFocusY))
            .ToList();
    }

    private static string? MainPhotoOf(PractitionerProfile profile)
        => profile.Gallery.FirstOrDefault().Key;
}
