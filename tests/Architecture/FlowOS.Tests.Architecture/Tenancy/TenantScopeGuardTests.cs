using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;

namespace FlowOS.Tests.Architecture.Tenancy;

public sealed class TenantScopeGuardTests
{
    [Fact]
    public void RequireTenant_ReturnsTenantId_WhenTenantScopeIsSet()
    {
        var accessor = new ScopedTenantContextAccessor();
        var tenantId = TenantId.New();

        using var _ = accessor.BeginScope(TenantScope.ForTenant(tenantId));

        var resolved = TenantScopeGuard.RequireTenant(accessor);

        Assert.Equal(tenantId, resolved);
    }

    [Fact]
    public void RequireTenant_Throws_WhenScopeIsMissing()
    {
        var accessor = new ScopedTenantContextAccessor();

        var exception = Assert.Throws<TenantContextMissingException>(() => TenantScopeGuard.RequireTenant(accessor));

        Assert.Equal(TenantContextMissingException.DefaultErrorCode, exception.ErrorCode);
    }

    [Fact]
    public void EnsureTenantAccess_Throws_WhenTenantOwnedResourceBelongsToAnotherTenant()
    {
        var accessor = new ScopedTenantContextAccessor();
        using var _ = accessor.BeginScope(TenantScope.ForTenant(TenantId.New()));
        var resource = new TenantOwnedStub(TenantId.New());

        var exception = Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(accessor, resource));

        Assert.Equal(TenantScopeViolationException.DefaultErrorCode, exception.ErrorCode);
    }

    [Fact]
    public void EnsureTenantAccess_Allows_WhenTenantOwnedResourceBelongsToCurrentTenant()
    {
        var accessor = new ScopedTenantContextAccessor();
        var tenantId = TenantId.New();
        var resource = new TenantOwnedStub(tenantId);

        using var _ = accessor.BeginScope(TenantScope.ForTenant(tenantId));

        TenantScopeGuard.EnsureTenantAccess(accessor, resource);
    }

    [Fact]
    public void GlobalScope_IsExplicit_AndDistinguishableFromMissingScope()
    {
        var accessor = new ScopedTenantContextAccessor();

        Assert.Equal(TenantScopeKind.None, accessor.Current.Scope.Kind);

        using (accessor.BeginScope(TenantScope.Global))
        {
            Assert.Equal(TenantScopeKind.Global, accessor.Current.Scope.Kind);
            TenantScopeGuard.RequireGlobal(accessor);
            Assert.Throws<TenantContextMissingException>(() => TenantScopeGuard.RequireTenant(accessor));
        }

        Assert.Equal(TenantScopeKind.None, accessor.Current.Scope.Kind);
    }

    [Fact]
    public void TenantScope_IsRestored_WhenNestedScopesAreDisposed()
    {
        var accessor = new ScopedTenantContextAccessor();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        using (accessor.BeginScope(TenantScope.ForTenant(tenantA)))
        {
            Assert.Equal(tenantA, TenantScopeGuard.RequireTenant(accessor));

            using (accessor.BeginScope(TenantScope.ForTenant(tenantB)))
            {
                Assert.Equal(tenantB, TenantScopeGuard.RequireTenant(accessor));
            }

            Assert.Equal(tenantA, TenantScopeGuard.RequireTenant(accessor));
        }

        Assert.Equal(TenantScopeKind.None, accessor.Current.Scope.Kind);
    }

    [Fact]
    public void RequireGlobal_Throws_WhenTenantScopeIsSet()
    {
        var accessor = new ScopedTenantContextAccessor();
        using var _ = accessor.BeginScope(TenantScope.ForTenant(TenantId.New()));

        var exception = Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.RequireGlobal(accessor));

        Assert.Equal("tenant.global_scope_required", exception.ErrorCode);
    }

    private sealed record TenantOwnedStub(TenantId TenantId) : ITenantOwned;
}
