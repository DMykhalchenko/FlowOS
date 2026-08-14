using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeTenantRepository : ITenantRepository
{
    private readonly List<Tenant> _stored = [];

    public void Add(Tenant tenant) => _stored.Add(tenant);

    public Task<Tenant?> FindAsync(TenantId id, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(t => t.Id == id));

    public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(t => t.Slug == slug));

    public Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(
        int skip, int take, CancellationToken cancellationToken, string? addressLocality = null)
        => throw new NotSupportedException();

    public Task<IReadOnlyList<Tenant>> ListActiveWithCoordinatesAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Tenant>>(
            [.. _stored.Where(t => t.Status == TenantStatus.Active && t.Coordinates.HasValue)]);

    public Task AddAsync(Tenant tenant, CancellationToken cancellationToken)
    {
        _stored.Add(tenant);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
