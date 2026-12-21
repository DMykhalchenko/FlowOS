// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Practitioner.Application.Hiding;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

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
