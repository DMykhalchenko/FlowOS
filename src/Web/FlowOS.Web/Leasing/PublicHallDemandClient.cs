// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Practitioner.Application.Hiding;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

// One open hall request as the public «Шукають зал» shows it (D52-X63b, #12320 layer 8, boards HallDemandPublic and DeskHallDemandPublic): when, how long, where, the ceiling, the
// people, what matters and the discipline — never who sent it. The request id and the teacher are not carried: a card names nobody and links to nothing about a person.
public sealed record PublicHallDemandCard(
    string CitySlug,
    string? DistrictSlug,
    HallSeekWhen When,
    HallSeekDuration Duration,
    long? MaxHourPriceKopecks,
    int People,
    IReadOnlyList<string> Needs,
    string? Discipline);

public interface IPublicHallDemandClient
{
    // The open requests of teachers whose profile is not hidden, newest first; none while Release.Leasing.SeekHall is off.
    Task<IReadOnlyList<PublicHallDemandCard>> GetAsync(CancellationToken cancellationToken);
}

// ADR-0014: one child scope per read — the page and the middleware both read it beside other components of the circuit.
public sealed class PublicHallDemandClient : IPublicHallDemandClient
{
    private readonly IServiceScopeFactory _scopes;

    public PublicHallDemandClient(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<IReadOnlyList<PublicHallDemandCard>> GetAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (!services.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.LeasingSeekHall))
            return [];

        var cities = services.GetRequiredService<ICityReference>().All.Select(c => c.Slug).ToList();
        var requests = await services.GetRequiredService<ListOpenHallSeekRequestsInCitiesHandler>()
            .HandleAsync(new ListOpenHallSeekRequestsInCitiesQuery(cities), cancellationToken).ConfigureAwait(false);
        var hidden = await services.GetRequiredService<IPractitionerHiddenActors>().GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);

        return
        [
            .. requests
                .Where(r => !hidden.Hides(r.TeacherActorId))
                .Select(r => new PublicHallDemandCard(r.Place.CitySlug, r.Place.DistrictSlug, r.When, r.Duration, r.MaxHourPriceKopecks, r.People, r.Needs, r.Discipline)),
        ];
    }
}
