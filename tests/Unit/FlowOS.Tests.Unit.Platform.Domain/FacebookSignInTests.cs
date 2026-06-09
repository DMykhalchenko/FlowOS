using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class FacebookSignInTests
{
    private static readonly TenantId Id = TenantId.New();

    [Fact]
    public void IsFacebookSignInEnabled_DefaultsToTrue()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        Assert.True(tenant.IsFacebookSignInEnabled);
    }

    [Fact]
    public void SetFacebookSignInEnabled_DisablesSignIn()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.SetFacebookSignInEnabled(false);

        Assert.False(tenant.IsFacebookSignInEnabled);
    }

    [Fact]
    public void SetFacebookSignInEnabled_ReEnablesSignIn()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.SetFacebookSignInEnabled(false);

        tenant.SetFacebookSignInEnabled(true);

        Assert.True(tenant.IsFacebookSignInEnabled);
    }

    [Fact]
    public void SetFacebookSignInEnabled_IsIdempotent()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.SetFacebookSignInEnabled(false);

        tenant.SetFacebookSignInEnabled(false);

        Assert.False(tenant.IsFacebookSignInEnabled);
    }
}
