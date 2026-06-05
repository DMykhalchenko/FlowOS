using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class TenantTests
{
    private static readonly TenantId Id = TenantId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public void Suspend_ActiveTenant_RaisesTenantSuspended()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.Suspend("admin@flowos.app", "policy violation", Now);

        Assert.Equal(TenantStatus.Suspended, tenant.Status);
        Assert.Single(tenant.DomainEvents.OfType<TenantSuspended>());
    }

    [Fact]
    public void Suspend_IsIdempotent()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Suspend("admin@flowos.app", "reason", Now);

        tenant.Suspend("admin@flowos.app", "reason2", Now);

        Assert.Single(tenant.DomainEvents.OfType<TenantSuspended>());
    }

    [Fact]
    public void Activate_SuspendedTenant_RaisesTenantActivated()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Suspend("admin@flowos.app", "reason", Now);

        tenant.Activate("admin@flowos.app", Now);

        Assert.Equal(TenantStatus.Active, tenant.Status);
        Assert.Single(tenant.DomainEvents.OfType<TenantActivated>());
    }

    [Fact]
    public void Activate_IsIdempotent()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.Activate("admin@flowos.app", Now);

        Assert.Empty(tenant.DomainEvents.OfType<TenantActivated>());
        Assert.Equal(TenantStatus.Active, tenant.Status);
    }

    [Fact]
    public void Deactivate_SuspendedTenant_RaisesTenantDeactivated()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Suspend("admin@flowos.app", "reason", Now);

        tenant.Deactivate("admin@flowos.app", "permanently closed", Now);

        Assert.Equal(TenantStatus.Deactivated, tenant.Status);
        Assert.Single(tenant.DomainEvents.OfType<TenantDeactivated>());
    }

    [Fact]
    public void Suspend_DeactivatedTenant_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Deactivate("admin@flowos.app", "reason", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.Suspend("admin@flowos.app", "r", Now));
        Assert.Equal("tenant.already_deactivated", ex.Message);
    }

    [Fact]
    public void Activate_DeactivatedTenant_Throws()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.Deactivate("admin@flowos.app", "reason", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => tenant.Activate("admin@flowos.app", Now));
        Assert.Equal("tenant.already_deactivated", ex.Message);
    }
}
