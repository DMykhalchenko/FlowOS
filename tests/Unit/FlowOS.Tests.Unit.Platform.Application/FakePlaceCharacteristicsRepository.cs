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

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}
