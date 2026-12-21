// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

public interface IDiscoverClient
{
    Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
        IReadOnlyList<string>? elements,
        IReadOnlyList<string>? disciplines,
        string? locality,
        string? nameContains,
        int pageSize,
        CancellationToken ct);

    Task<IReadOnlyList<SpaceSearchResultDto>> SearchSpacesAsync(
        IReadOnlyList<string>? disciplineNames,
        CancellationToken ct);

    // #8389 — the total the catalogue switcher's «Викладачі» cell shows: every listed practitioner the page's own
    // city filter lets through, not the window the cards have loaded so far.
    Task<int> CountPractitionersAsync(string? locality, CancellationToken ct);
}
