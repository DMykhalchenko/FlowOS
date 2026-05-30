using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;

namespace FlowOS.Tests.Architecture.Tenancy;

public sealed class TenantIsolationEnforcementTests
{
    [Fact]
    public void ITenantOwned_ExposesTenantId_Contract()
    {
        var tenantIdProperty = typeof(ITenantOwned).GetProperty(nameof(ITenantOwned.TenantId));

        Assert.NotNull(tenantIdProperty);
        Assert.Equal(typeof(TenantId), tenantIdProperty!.PropertyType);
    }

    [Fact]
    public void RequireTenant_RejectsGlobalScope()
    {
        var accessor = new ScopedTenantContextAccessor();
        using var _ = accessor.BeginScope(TenantScope.Global);

        var exception = Assert.Throws<TenantContextMissingException>(() => TenantScopeGuard.RequireTenant(accessor));

        Assert.Equal(TenantContextMissingException.DefaultErrorCode, exception.ErrorCode);
    }

    [Fact]
    public void EnsureTenantAccess_RejectsMissingTenantContext()
    {
        var accessor = new ScopedTenantContextAccessor();
        var tenantOwned = new TenantOwnedStub(TenantId.New());

        var exception = Assert.Throws<TenantContextMissingException>(() => TenantScopeGuard.EnsureTenantAccess(accessor, tenantOwned));

        Assert.Equal(TenantContextMissingException.DefaultErrorCode, exception.ErrorCode);
    }

    private sealed record TenantOwnedStub(TenantId TenantId) : ITenantOwned;
}
