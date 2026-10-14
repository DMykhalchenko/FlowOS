using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Places;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakePlaceCharacteristicsRepository : IPlaceCharacteristicsRepository
{
    private PlaceCharacteristics? _stored;

    public Task<PlaceCharacteristics?> FindAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(_stored?.TenantId == tenantId ? _stored : null);

    public Task<PlaceCharacteristics> GetOrCreateAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        if (_stored is null || _stored.TenantId != tenantId)
            _stored = PlaceCharacteristics.Create(tenantId);
        return Task.FromResult(_stored);
    }

    public Task<IReadOnlyList<PlaceCharacteristics>> SearchByDisciplinesAsync(IReadOnlyList<string> disciplineNames, CancellationToken cancellationToken)
    {
        IReadOnlyList<PlaceCharacteristics> result = _stored is not null
            && _stored.DisciplinesWelcomed.Any(d => disciplineNames.Contains(d, StringComparer.OrdinalIgnoreCase))
            ? [_stored]
            : [];
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<TenantId>> SearchTenantsByAmenitiesAsync(IReadOnlyList<string> amenityKeys, CancellationToken cancellationToken)
    {
        IReadOnlyList<TenantId> result = _stored is not null && amenityKeys.Count > 0
            && amenityKeys.All(k => _stored.Amenities.Any(a => string.Equals(a.Key, k, StringComparison.OrdinalIgnoreCase)))
            ? [_stored.TenantId]
            : [];
        return Task.FromResult(result);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}
