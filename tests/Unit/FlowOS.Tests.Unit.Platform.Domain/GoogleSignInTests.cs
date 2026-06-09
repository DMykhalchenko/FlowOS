using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class GoogleSignInTests
{
    private static readonly TenantId Id = TenantId.New();

    [Fact]
    public void IsGoogleSignInEnabled_DefaultsToTrue()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        Assert.True(tenant.IsGoogleSignInEnabled);
    }

    [Fact]
    public void SetGoogleSignInEnabled_DisablesSignIn()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");

        tenant.SetGoogleSignInEnabled(false);

        Assert.False(tenant.IsGoogleSignInEnabled);
    }

    [Fact]
    public void SetGoogleSignInEnabled_ReEnablesSignIn()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.SetGoogleSignInEnabled(false);

        tenant.SetGoogleSignInEnabled(true);

        Assert.True(tenant.IsGoogleSignInEnabled);
    }

    [Fact]
    public void SetGoogleSignInEnabled_IsIdempotent()
    {
        var tenant = Tenant.Create(Id, "Studio A", "studio-a");
        tenant.SetGoogleSignInEnabled(false);

        tenant.SetGoogleSignInEnabled(false);

        Assert.False(tenant.IsGoogleSignInEnabled);
    }
}
