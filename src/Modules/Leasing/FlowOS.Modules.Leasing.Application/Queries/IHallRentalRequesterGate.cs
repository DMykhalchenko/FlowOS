// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Leasing.Application.Queries;

// The two doors a hall rental request has (#8013, after #8008): the requester has a practitioner profile, and the hall is not their own. Profiles and
// studio hosts are Platform's, which Leasing must not reference, so this is a port the Web layer answers — the way IStudioHallDirectory is for halls.
// RequestHallRentalHandler asks it first, so the handler is safe for any caller and not only for the sheet that already checks the same two things.
public interface IHallRentalRequesterGate
{
    /// <exception cref="InvalidOperationException">hall_search.practitioner_required when the requester has no practitioner profile;
    /// hall_rental.own_hall when the requester is a Host of the landlord studio.</exception>
    Task EnsureMayRequestAsync(PlatformActorId requester, TenantId landlordTenantId, CancellationToken cancellationToken);
}
