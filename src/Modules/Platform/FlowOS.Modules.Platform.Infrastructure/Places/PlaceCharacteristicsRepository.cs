// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Places;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Places;

internal sealed class PlaceCharacteristicsRepository : IPlaceCharacteristicsRepository
{
    private readonly PlatformDbContext _db;

    public PlaceCharacteristicsRepository(PlatformDbContext db) => _db = db;

    public async Task<PlaceCharacteristics?> FindAsync(TenantId tenantId, CancellationToken cancellationToken)
        => await _db.PlaceCharacteristics
            .FirstOrDefaultAsync(p => p.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false);

    public async Task<PlaceCharacteristics> GetOrCreateAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var existing = await FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return existing;

        var created = PlaceCharacteristics.Create(tenantId);
        _db.PlaceCharacteristics.Add(created);
        return created;
    }

    public async Task<IReadOnlyList<PlaceCharacteristics>> SearchByDisciplinesAsync(IReadOnlyList<string> disciplineNames, CancellationToken cancellationToken)
    {
        var all = await _db.PlaceCharacteristics.ToListAsync(cancellationToken).ConfigureAwait(false);
        return all
            .Where(p => p.DisciplinesWelcomed.Any(d => disciplineNames.Contains(d, StringComparer.OrdinalIgnoreCase)))
            .ToList();
    }

    // The jsonb column cannot be matched by substring (the keys sit inside objects), and the set of places is small,
    // so this reads them and filters in memory — the same posture SearchByDisciplinesAsync takes.
    public async Task<IReadOnlyList<TenantId>> SearchTenantsByAmenitiesAsync(
        IReadOnlyList<string> amenityKeys, CancellationToken cancellationToken)
    {
        if (amenityKeys.Count == 0)
            return [];

        var all = await _db.PlaceCharacteristics.ToListAsync(cancellationToken).ConfigureAwait(false);
        return all
            .Where(p => amenityKeys.All(key => p.Amenities.Any(a => string.Equals(a.Key, key, StringComparison.OrdinalIgnoreCase))))
            .Select(p => p.TenantId)
            .ToList();
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
