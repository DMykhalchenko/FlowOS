// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

/// <summary>One DI scope per call, like <see cref="FindHallClient"/> (ADR-0014).</summary>
public sealed class RentHallClient : IRentHallClient
{
    private readonly IServiceScopeFactory _scopes;

    public RentHallClient(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<HallQuote> QuoteAsync(HallWindow window, CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var landlord = new TenantId(window.LandlordTenantId);
        var terms = await scope.ServiceProvider.GetRequiredService<IRentalTermsRepository>()
            .ResolveAsync(landlord, window.HallId, cancellationToken).ConfigureAwait(false);
        if (terms is not { IsRentable: true })
            throw new InvalidOperationException("hall_rental.hall_not_rentable");

        var zone = await ZoneOfAsync(scope.ServiceProvider, landlord, cancellationToken).ConfigureAwait(false);
        return new HallQuote(terms.PriceOf(window.StartUtc, window.EndUtc, zone), window.EndUtc);
    }

    public async Task<HallRentalOutcome> RequestAsync(
        PlatformActorId requester, IReadOnlyCollection<TenantId> ownStudios, HallWindow window, CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var landlord = new TenantId(window.LandlordTenantId);

        // The same two doors the search has (FindFreeHallsHandler): a person with a practitioner profile, and not the landlord of the hall. The sheet is only
        // the way in; a request that reaches this method by any other route meets them here (#8008).
        _ = await scope.ServiceProvider.GetRequiredService<GetOwnPractitionerProfileHandler>()
                .HandleAsync(new GetOwnPractitionerProfileQuery(requester), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.HallSearch.PractitionerRequired);
        if (ownStudios.Contains(landlord))
            throw new InvalidOperationException(DomainErrorCodes.HallRental.OwnHall);

        var zone = await ZoneOfAsync(scope.ServiceProvider, landlord, cancellationToken).ConfigureAwait(false);
        var request = await scope.ServiceProvider.GetRequiredService<RequestHallRentalHandler>()
            .HandleAsync(
                new RequestHallRentalCommand(landlord, requester, window.HallId, window.StartUtc, window.EndUtc, zone.Id),
                cancellationToken)
            .ConfigureAwait(false);
        return new HallRentalOutcome(request.Id.Value, request.Status == HallRentalStatus.Confirmed);
    }

    // The studio's own clock: «Години для оренди», the evening and «past» are all read on it, so a request sent with the wrong zone is judged on the wrong day.
    private static async Task<TimeZoneInfo> ZoneOfAsync(IServiceProvider services, TenantId landlord, CancellationToken cancellationToken)
    {
        var tenant = await services.GetRequiredService<ITenantRepository>().FindAsync(landlord, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("hall_rental.hall_not_rentable");
        return TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId);
    }
}
