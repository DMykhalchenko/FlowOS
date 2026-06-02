using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

public sealed class TenantIntegrationTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public void Create_WithValidProviderCapability_CreatesInPendingState()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, UserId, Now);

        Assert.Equal(IntegrationStatus.Pending, integration.Status);
        Assert.False(integration.IsEnabled);
        Assert.Equal(Tenant, integration.TenantId);
        Assert.Equal(ExternalProvider.Google, integration.Provider);
        Assert.Equal(ExternalCapability.CalendarSync, integration.Capability);
    }

    [Fact]
    public void Create_WithInvalidProviderCapability_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            TenantIntegration.Create(Tenant, ExternalProvider.Google, ExternalCapability.AdsConversion, UserId, Now));

        Assert.Equal(IntegrationErrors.ProviderCapabilityMismatch, ex.Message);
    }

    [Fact]
    public void Activate_SetsActiveAndEnabled()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Google, ExternalCapability.SocialLogin, UserId, Now);
        integration.Activate(Now.AddMinutes(1));

        Assert.Equal(IntegrationStatus.Active, integration.Status);
        Assert.True(integration.IsEnabled);
        Assert.NotNull(integration.LastSyncAt);
        Assert.Null(integration.LastError);
    }

    [Fact]
    public void Deactivate_SetsInactiveAndDisabled()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Meta, ExternalCapability.Messaging, UserId, Now);
        integration.Activate(Now);
        integration.Deactivate(Now.AddMinutes(5));

        Assert.Equal(IntegrationStatus.Inactive, integration.Status);
        Assert.False(integration.IsEnabled);
    }

    [Fact]
    public void RecordError_SetsErrorStatusAndMessage()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Meta, ExternalCapability.SocialLogin, UserId, Now);
        integration.RecordError("token_expired", Now);

        Assert.Equal(IntegrationStatus.Error, integration.Status);
        Assert.Equal("token_expired", integration.LastError);
    }

    [Theory]
    [InlineData(ExternalProvider.Google, ExternalCapability.SocialLogin, true)]
    [InlineData(ExternalProvider.Google, ExternalCapability.CalendarSync, true)]
    [InlineData(ExternalProvider.Google, ExternalCapability.AdsConversion, false)]
    [InlineData(ExternalProvider.Google, ExternalCapability.Messaging, false)]
    [InlineData(ExternalProvider.Meta, ExternalCapability.SocialLogin, true)]
    [InlineData(ExternalProvider.Meta, ExternalCapability.Messaging, true)]
    [InlineData(ExternalProvider.Meta, ExternalCapability.CalendarSync, false)]
    [InlineData(ExternalProvider.Meta, ExternalCapability.Analytics, false)]
    public void IsCapabilityAllowed_ReturnsExpected(ExternalProvider provider, ExternalCapability capability, bool expected)
    {
        Assert.Equal(expected, IntegrationErrors.IsCapabilityAllowed(provider, capability));
    }
}
