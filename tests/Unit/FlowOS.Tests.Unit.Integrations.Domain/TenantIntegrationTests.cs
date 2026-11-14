using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;
using FlowOS.Modules.Integrations.Domain.Events;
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
    public void Activate_RaisesTenantIntegrationActivated()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Google, ExternalCapability.SocialLogin, UserId, Now);
        integration.Activate(Now.AddMinutes(1));

        var raised = Assert.Single(integration.DomainEvents);
        var evt = Assert.IsType<TenantIntegrationActivated>(raised);
        Assert.Equal(integration.Id, evt.TenantIntegrationId);
        Assert.Equal(Tenant, evt.TenantId);
        Assert.Equal(ExternalProvider.Google, evt.Provider);
        Assert.Equal(ExternalCapability.SocialLogin, evt.Capability);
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
    public void Deactivate_RaisesTenantIntegrationDeactivated()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Meta, ExternalCapability.Messaging, UserId, Now);
        integration.Activate(Now);
        integration.ClearDomainEvents();
        integration.Deactivate(Now.AddMinutes(5));

        var raised = Assert.Single(integration.DomainEvents);
        Assert.IsType<TenantIntegrationDeactivated>(raised);
    }

    [Fact]
    public void RecordError_SetsErrorStatusAndMessage()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Meta, ExternalCapability.SocialLogin, UserId, Now);
        integration.RecordError("token_expired", Now);

        Assert.Equal(IntegrationStatus.Error, integration.Status);
        Assert.Equal("token_expired", integration.LastError);
    }

    [Fact]
    public void RecordError_RaisesTenantIntegrationErrorRecorded()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Meta, ExternalCapability.SocialLogin, UserId, Now);
        integration.RecordError("token_expired", Now);

        var raised = Assert.Single(integration.DomainEvents);
        var evt = Assert.IsType<TenantIntegrationErrorRecorded>(raised);
        Assert.Equal("token_expired", evt.ErrorMessage);
    }

    [Fact]
    public void MarkDegraded_FromActive_SetsDegradedAndKeepsEnabled()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, UserId, Now);
        integration.Activate(Now);
        integration.ClearDomainEvents();
        integration.MarkDegraded("calendar_sync_retry", Now.AddMinutes(2));

        Assert.Equal(IntegrationStatus.Degraded, integration.Status);
        Assert.True(integration.IsEnabled);
        Assert.Equal("calendar_sync_retry", integration.LastError);

        var raised = Assert.Single(integration.DomainEvents);
        var evt = Assert.IsType<TenantIntegrationDegraded>(raised);
        Assert.Equal("calendar_sync_retry", evt.Reason);
    }

    [Fact]
    public void MarkDegraded_WhenPending_Throws()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, UserId, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => integration.MarkDegraded("x", Now));

        Assert.Equal(IntegrationErrors.IntegrationNotActive, ex.Message);
    }

    [Fact]
    public void MarkDegraded_WhenAlreadyDegraded_IsReentrantAndUpdatesReason()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, UserId, Now);
        integration.Activate(Now);
        integration.MarkDegraded("first_failure", Now.AddMinutes(2));
        integration.ClearDomainEvents();

        integration.MarkDegraded("second_failure", Now.AddMinutes(4));

        Assert.Equal(IntegrationStatus.Degraded, integration.Status);
        Assert.Equal("second_failure", integration.LastError);
        var raised = Assert.Single(integration.DomainEvents);
        var evt = Assert.IsType<TenantIntegrationDegraded>(raised);
        Assert.Equal("second_failure", evt.Reason);
    }

    [Fact]
    public void MarkDegraded_WhenInactive_Throws()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, UserId, Now);
        integration.Activate(Now);
        integration.Deactivate(Now.AddMinutes(1));

        var ex = Assert.Throws<InvalidOperationException>(() => integration.MarkDegraded("x", Now.AddMinutes(2)));

        Assert.Equal(IntegrationErrors.IntegrationNotActive, ex.Message);
    }

    [Fact]
    public void MarkRecovered_FromDegraded_ReturnsToActive()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, UserId, Now);
        integration.Activate(Now);
        integration.MarkDegraded("calendar_sync_retry", Now.AddMinutes(2));
        integration.ClearDomainEvents();
        integration.MarkRecovered(Now.AddMinutes(5));

        Assert.Equal(IntegrationStatus.Active, integration.Status);
        Assert.Null(integration.LastError);

        var raised = Assert.Single(integration.DomainEvents);
        Assert.IsType<TenantIntegrationRecovered>(raised);
    }

    [Fact]
    public void MarkRecovered_WhenNotDegraded_Throws()
    {
        var integration = TenantIntegration.Create(Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, UserId, Now);
        integration.Activate(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => integration.MarkRecovered(Now));

        Assert.Equal(IntegrationErrors.IntegrationNotDegraded, ex.Message);
    }

    [Theory]
    [InlineData(ExternalProvider.Google, ExternalCapability.SocialLogin, true)]
    [InlineData(ExternalProvider.Google, ExternalCapability.CalendarSync, true)]
    [InlineData(ExternalProvider.Google, ExternalCapability.BusinessProfile, true)]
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
