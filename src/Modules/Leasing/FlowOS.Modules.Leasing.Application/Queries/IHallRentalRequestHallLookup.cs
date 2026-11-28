// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Queries;

// The hall (its id) each of a SET of rental requests asks for, in one round-trip and across tenants, without loading the aggregate — a screen
// that lists rows about requests («Підтвердити оренду» is an item about one) wants the hall's name and not the request. A request that does not
// exist is absent from the result.
//
// CROSS-TENANT BY DESIGN, and safe only on one precondition: the ids come from rows the caller was ALREADY allowed to read (the space's own
// action items). It is not a way to find a request by guessing an id, and a caller must not feed it ids from a request.
public interface IHallRentalRequestHallLookup
{
    Task<IReadOnlyDictionary<HallRentalRequestId, Guid>> GetHallIdsAsync(
        IReadOnlyCollection<HallRentalRequestId> ids, CancellationToken cancellationToken);

    // Who asks (the requesting teacher's actor id) for each of the same SET — the row says «Марія Б. · оренда» (#11654). The same precondition and the same shape:
    // ids from rows the caller already reads, one round-trip, a request that does not exist is absent.
    Task<IReadOnlyDictionary<HallRentalRequestId, PlatformActorId>> GetRequesterIdsAsync(
        IReadOnlyCollection<HallRentalRequestId> ids, CancellationToken cancellationToken);
}
