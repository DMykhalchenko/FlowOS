// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence;

public sealed class HallRentalRequestHallLookup : IHallRentalRequestHallLookup
{
    private readonly LeasingDbContext _db;

    public HallRentalRequestHallLookup(LeasingDbContext db) => _db = db;

    public async Task<IReadOnlyDictionary<HallRentalRequestId, Guid>> GetHallIdsAsync(
        IReadOnlyCollection<HallRentalRequestId> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return new Dictionary<HallRentalRequestId, Guid>();

        var wanted = ids.Distinct().ToList();
        var rows = await _db.HallRentalRequests
            .AsNoTracking()
            .Where(r => wanted.Contains(r.Id))
            .Select(r => new { r.Id, r.HallId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.Id, r => r.HallId);
    }

    public async Task<IReadOnlyDictionary<HallRentalRequestId, PlatformActorId>> GetRequesterIdsAsync(
        IReadOnlyCollection<HallRentalRequestId> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return new Dictionary<HallRentalRequestId, PlatformActorId>();

        var wanted = ids.Distinct().ToList();
        var rows = await _db.HallRentalRequests
            .AsNoTracking()
            .Where(r => wanted.Contains(r.Id))
            .Select(r => new { r.Id, r.RequesterActorId })
            // order-free: a lookup keyed by request id, read into a dictionary — not a list a person reads
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.Id, r => r.RequesterActorId);
    }
}
