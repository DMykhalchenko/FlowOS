using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Studios;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public sealed class StudioProvisioningTests
{
    [Fact]
    public async Task CreateStudioAsync_WithCreatorEmail_DefaultsBillingContactEmail()
    {
        var tenants = new FakeTenantRepository();
        var halls = new CreateHallHandler(new FakeHallRepository());

        await StudioProvisioning.CreateStudioAsync(
            tenants, halls, TenantId.New(), "Jane's Studio", "jane-studio", CancellationToken.None,
            creatorEmail: "jane@example.com");

        Assert.Equal("jane@example.com", tenants.Added.Single().BillingContactEmail?.Value);
    }

    [Fact]
    public async Task CreateStudioAsync_WithoutCreatorEmail_LeavesBillingContactEmailNull()
    {
        var tenants = new FakeTenantRepository();
        var halls = new CreateHallHandler(new FakeHallRepository());

        await StudioProvisioning.CreateStudioAsync(
            tenants, halls, TenantId.New(), "Jane's Studio", "jane-studio", CancellationToken.None);

        Assert.Null(tenants.Added.Single().BillingContactEmail);
    }

    [Fact]
    public async Task CreateStudioAsync_WithMalformedCreatorEmail_LeavesBillingContactEmailNull()
    {
        var tenants = new FakeTenantRepository();
        var halls = new CreateHallHandler(new FakeHallRepository());

        await StudioProvisioning.CreateStudioAsync(
            tenants, halls, TenantId.New(), "Jane's Studio", "jane-studio", CancellationToken.None,
            creatorEmail: "not-an-email");

        Assert.Null(tenants.Added.Single().BillingContactEmail);
    }

    private sealed class FakeTenantRepository : ITenantRepository
    {
        public List<Tenant> Added { get; } = [];

        public Task<Tenant?> FindAsync(TenantId id, CancellationToken cancellationToken)
            => Task.FromResult(Added.FirstOrDefault(t => t.Id == id));

        public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken cancellationToken)
            => Task.FromResult(Added.FirstOrDefault(t => t.Slug == slug));

        public Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(
            int skip, int take, CancellationToken cancellationToken, string? addressLocality = null)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<Tenant>> ListActiveWithCoordinatesAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task AddAsync(Tenant tenant, CancellationToken cancellationToken)
        {
            Added.Add(tenant);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeHallRepository : IHallRepository
    {
        public Task<Hall?> FindAsync(HallId id, TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<Hall?>(null);

        public Task<IReadOnlyList<Hall>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Hall>>([]);

        public Task AddAsync(Hall hall, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DeleteAsync(Hall hall, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
