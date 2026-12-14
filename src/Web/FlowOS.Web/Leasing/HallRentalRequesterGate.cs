// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Attendance;

namespace FlowOS.Web.Leasing;

// #8013 — the answer to IHallRentalRequesterGate: a practitioner profile (the search's own door, FindFreeHalls) and not a Host of the landlord studio (the
// sheet's «own studios» come from the sign-in claims; here the same fact is read from the Host accounts themselves, so a caller without the sheet meets it too).
public sealed class HallRentalRequesterGate : IHallRentalRequesterGate
{
    private readonly GetOwnPractitionerProfileHandler _profiles;
    private readonly ITenantHostResolver _hosts;

    public HallRentalRequesterGate(GetOwnPractitionerProfileHandler profiles, ITenantHostResolver hosts)
    {
        _profiles = profiles;
        _hosts = hosts;
    }

    public async Task EnsureMayRequestAsync(PlatformActorId requester, TenantId landlordTenantId, CancellationToken cancellationToken)
    {
        _ = await _profiles.HandleAsync(new GetOwnPractitionerProfileQuery(requester), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.HallSearch.PractitionerRequired);

        if (await _hosts.IsHostOfTenantAsync(landlordTenantId, requester, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.HallRental.OwnHall);
    }
}
