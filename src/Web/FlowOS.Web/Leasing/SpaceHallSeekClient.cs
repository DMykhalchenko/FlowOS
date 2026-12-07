// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

// «Шукають зал» at the host (D52-X63b, #12320 layer 3): the open requests of teachers that fit this space's halls for rent — the same city, a hall with
// room for the people, and a price the teacher's ceiling reaches — each with the teacher's name and the link of their public profile.
public sealed record SpaceHallSeekRow(
    Guid RequestId,
    string TeacherName,
    string ProfileSlug,
    HallSeekWhen When,
    HallSeekDuration Duration,
    HallSeekArrangement Arrangement,
    long? MaxHourPriceKopecks,
    int People,
    IReadOnlyList<string> Needs,
    string? Discipline);

public interface ISpaceHallSeekClient
{
    // The tenant is the signed-in host's, passed by the caller from the session. A space that has no city the catalogue knows, or no hall for rent, sees none.
    Task<IReadOnlyList<SpaceHallSeekRow>> ListAsync(TenantId tenant, CancellationToken cancellationToken);
}

// One DI scope per call (ADR-0014).
public sealed class SpaceHallSeekClient : ISpaceHallSeekClient
{
    private readonly IServiceScopeFactory _scopes;

    public SpaceHallSeekClient(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<IReadOnlyList<SpaceHallSeekRow>> ListAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var studio = await services.GetRequiredService<ITenantRepository>().FindAsync(tenant, cancellationToken).ConfigureAwait(false);
        if (studio is null || !services.GetRequiredService<ICityReference>().TryResolveLocality(studio.AddressLocality, out var city))
            return [];

        var halls = await services.GetRequiredService<IHallRepository>().GetByTenantAsync(tenant, cancellationToken).ConfigureAwait(false);
        var terms = services.GetRequiredService<IRentalTermsRepository>();
        var rentable = new List<(int Capacity, long HourPriceKopecks)>();
        foreach (var hall in halls)
        {
            var rental = await terms.ResolveAsync(tenant, hall.Id.Value, cancellationToken).ConfigureAwait(false);
            if (rental is { IsRentable: true })
                rentable.Add((hall.Capacity, rental.HourPriceKopecks));
        }

        if (rentable.Count == 0)
            return [];

        var requests = await services.GetRequiredService<ListOpenHallSeekRequestsInCitiesHandler>()
            .HandleAsync(new ListOpenHallSeekRequestsInCitiesQuery([city.Slug]), cancellationToken).ConfigureAwait(false);

        var profiles = services.GetRequiredService<IPractitionerProfileRepository>();
        var hidden = await services.GetRequiredService<IPractitionerHiddenActors>().GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);
        var rows = new List<SpaceHallSeekRow>();
        foreach (var request in requests)
        {
            if (!Fits(request, rentable) || hidden.Hides(request.TeacherActorId))
                continue;

            // A teacher with no public profile cannot be linked to, and the board shows the name as the way to it: such a request is not shown.
            var profile = await profiles.FindByActorAsync(request.TeacherActorId, cancellationToken).ConfigureAwait(false);
            if (profile is not { IsLinkable: true } || string.IsNullOrWhiteSpace(profile.DisplayName))
                continue;

            rows.Add(new SpaceHallSeekRow(
                request.Id, profile.DisplayName.Trim(), profile.Slug.Value, request.When, request.Duration, request.Arrangement,
                request.MaxHourPriceKopecks, request.People, request.Needs, request.Discipline));
        }

        return rows;
    }

    // Size and price are read against the SAME hall: a big hall that is too dear and a cheap one that is too small do not add up to a fit.
    internal static bool Fits(HallSeekRequestForHostDto request, IReadOnlyList<(int Capacity, long HourPriceKopecks)> halls)
        => halls.Any(h => h.Capacity >= request.People && (request.MaxHourPriceKopecks is not { } ceiling || h.HourPriceKopecks <= ceiling));
}
