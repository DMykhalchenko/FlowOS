using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Integrations.Domain;

public sealed class TenantIntegrationTenantIsolationTests
{
    private static IntegrationsDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<IntegrationsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new IntegrationsDbContext(options);
    }

    [Fact]
    public async Task GetByTenant_ReturnsOnlyOwnTenantIntegrations()
    {
        using var db = CreateDb();
        var repo = new TenantIntegrationRepository(db);
        var now = DateTimeOffset.UtcNow;

        var tenant1 = TenantId.New();
        var tenant2 = TenantId.New();
        var userId = Guid.NewGuid();

        var i1 = TenantIntegration.Create(tenant1, ExternalProvider.Google, ExternalCapability.CalendarSync, userId, now);
        var i2 = TenantIntegration.Create(tenant2, ExternalProvider.Meta, ExternalCapability.Messaging, userId, now);
        await repo.AddAsync(i1, CancellationToken.None);
        await repo.AddAsync(i2, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);

        var result = await repo.GetByTenantAsync(tenant1, CancellationToken.None);

        Assert.Single(result);
        Assert.Equal(tenant1, result[0].TenantId);
    }

    [Fact]
    public async Task FindAsync_CrossTenantLookup_ReturnsNull()
    {
        using var db = CreateDb();
        var repo = new TenantIntegrationRepository(db);
        var now = DateTimeOffset.UtcNow;

        var owner = TenantId.New();
        var other = TenantId.New();
        var userId = Guid.NewGuid();

        var integration = TenantIntegration.Create(owner, ExternalProvider.Google, ExternalCapability.SocialLogin, userId, now);
        await repo.AddAsync(integration, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);

        var result = await repo.FindAsync(other, ExternalProvider.Google, ExternalCapability.SocialLogin, CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public void TenantScopeGuard_WithDifferentTenant_ThrowsIsolationViolation()
    {
        var ownerTenant = TenantId.New();
        var otherTenant = TenantId.New();
        var accessor = new ScopedTenantContextAccessor();
        using var _ = accessor.BeginScope(TenantScope.ForTenant(otherTenant));

        var integration = TenantIntegration.Create(ownerTenant, ExternalProvider.Google, ExternalCapability.SocialLogin, Guid.NewGuid(), DateTimeOffset.UtcNow);

        Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(accessor, integration));
    }

    [Fact]
    public void TenantScopeGuard_WithMatchingTenant_AllowsAccess()
    {
        var tenantId = TenantId.New();
        var accessor = new ScopedTenantContextAccessor();
        using var _ = accessor.BeginScope(TenantScope.ForTenant(tenantId));

        var integration = TenantIntegration.Create(tenantId, ExternalProvider.Meta, ExternalCapability.Messaging, Guid.NewGuid(), DateTimeOffset.UtcNow);

        TenantScopeGuard.EnsureTenantAccess(accessor, integration);
    }
}
