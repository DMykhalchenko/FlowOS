// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4411).
public sealed class ActivateDeactivateTenantCalendarSyncTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 2, 12, 0, 0, TimeSpan.Zero);

    private static (TenantId Tenant, StubIntegrationRepository Integrations, StubAccountRepository Accounts, TenantIntegration Integration) Seed(
        bool connected = true)
    {
        var tenant = TenantId.New();
        var integrations = new StubIntegrationRepository();
        var accounts = new StubAccountRepository();

        var integration = TenantIntegration.Create(tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, Guid.NewGuid(), Now);
        integrations.Items.Add(integration);

        if (connected)
        {
            var account = ExternalAccount.Connect(
                tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
                "ext-ref", "access-ref", "refresh-ref", Now.AddHours(1), Guid.NewGuid(), Now);
            accounts.Items.Add(account);
        }

        return (tenant, integrations, accounts, integration);
    }

    // A connected account with no TenantIntegration row is a real intermediate state the OAuth connect
    // flow (#3173) can leave behind — activation must say so plainly rather than NRE or silently create one.
    [Fact]
    public async Task Activate_WithConnectedAccountButNoIntegrationRow_ThrowsTenantIntegrationNotFound()
    {
        var tenant = TenantId.New();
        var integrations = new StubIntegrationRepository();
        var accounts = new StubAccountRepository();
        accounts.Items.Add(ExternalAccount.Connect(
            tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
            "ext-ref", "access-ref", "refresh-ref", Now.AddHours(1), Guid.NewGuid(), Now));
        var handler = new ActivateTenantCalendarSyncHandler(integrations, accounts);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new ActivateTenantCalendarSyncCommand(tenant, CallerIsHost: true, Now), CancellationToken.None));

        Assert.Equal(IntegrationErrors.TenantIntegrationNotFound, ex.Message);
    }

    [Fact]
    public async Task Activate_ByHost_ActivatesTheIntegration()
    {
        var (tenant, integrations, accounts, integration) = Seed();
        var handler = new ActivateTenantCalendarSyncHandler(integrations, accounts);

        await handler.HandleAsync(new ActivateTenantCalendarSyncCommand(tenant, CallerIsHost: true, Now.AddMinutes(5)), CancellationToken.None);

        Assert.Equal(IntegrationStatus.Active, integration.Status);
        Assert.True(integration.IsEnabled);
    }

    [Fact]
    public async Task Activate_ByNonHost_ThrowsCallerNotAuthorized_AndLeavesIntegrationUntouched()
    {
        var (tenant, integrations, accounts, integration) = Seed();
        var handler = new ActivateTenantCalendarSyncHandler(integrations, accounts);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new ActivateTenantCalendarSyncCommand(tenant, CallerIsHost: false, Now), CancellationToken.None));

        Assert.Equal(IntegrationErrors.CallerNotAuthorized, ex.Message);
        Assert.Equal(IntegrationStatus.Pending, integration.Status);
    }

    [Fact]
    public async Task Activate_WithoutConnectedAccount_ThrowsAccountNotConnected()
    {
        var (tenant, integrations, accounts, _) = Seed(connected: false);
        var handler = new ActivateTenantCalendarSyncHandler(integrations, accounts);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new ActivateTenantCalendarSyncCommand(tenant, CallerIsHost: true, Now), CancellationToken.None));

        Assert.Equal(IntegrationErrors.AccountNotConnected, ex.Message);
    }

    // The connected-account check runs first, so a tenant with neither a connection nor an integration
    // surfaces the same "not connected" message a tenant mid-OAuth-flow would see — both are, from the
    // caller's point of view, "there is nothing here yet". Tenant isolation is what's actually asserted:
    // seeding another tenant's data must never leak into this tenant's activation.
    [Fact]
    public async Task Activate_ForAnotherTenant_ThrowsAccountNotConnected_NotTheSeededTenantsIntegration()
    {
        var (_, integrations, accounts, integration) = Seed();
        var handler = new ActivateTenantCalendarSyncHandler(integrations, accounts);
        var otherTenant = TenantId.New();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new ActivateTenantCalendarSyncCommand(otherTenant, CallerIsHost: true, Now), CancellationToken.None));

        Assert.Equal(IntegrationErrors.AccountNotConnected, ex.Message);
        Assert.Equal(IntegrationStatus.Pending, integration.Status);
    }

    // The Degraded-state interaction the DoD explicitly asks for: re-enabling from Degraded is a
    // RECOVERY (MarkRecovered), not a fresh Activate — it clears LastError and stamps LastSyncAt the
    // same way a successful retry would, rather than silently resetting through Activate's own path.
    [Fact]
    public async Task Activate_WhenDegraded_RecoversRatherThanReactivating()
    {
        var (tenant, integrations, accounts, integration) = Seed();
        integration.Activate(Now);
        integration.MarkDegraded("token refresh failed", Now.AddMinutes(1));
        var handler = new ActivateTenantCalendarSyncHandler(integrations, accounts);

        await handler.HandleAsync(new ActivateTenantCalendarSyncCommand(tenant, CallerIsHost: true, Now.AddMinutes(2)), CancellationToken.None);

        Assert.Equal(IntegrationStatus.Active, integration.Status);
        Assert.Null(integration.LastError);
        Assert.Equal(Now.AddMinutes(2), integration.LastSyncAt);
    }

    [Fact]
    public async Task Deactivate_ByHost_DeactivatesTheIntegration()
    {
        var (tenant, integrations, _, integration) = Seed();
        integration.Activate(Now);
        var handler = new DeactivateTenantCalendarSyncHandler(integrations);

        await handler.HandleAsync(new DeactivateTenantCalendarSyncCommand(tenant, CallerIsHost: true, Now.AddMinutes(5)), CancellationToken.None);

        Assert.Equal(IntegrationStatus.Inactive, integration.Status);
        Assert.False(integration.IsEnabled);
    }

    [Fact]
    public async Task Deactivate_ByNonHost_ThrowsCallerNotAuthorized_AndLeavesIntegrationUntouched()
    {
        var (tenant, integrations, _, integration) = Seed();
        integration.Activate(Now);
        var handler = new DeactivateTenantCalendarSyncHandler(integrations);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new DeactivateTenantCalendarSyncCommand(tenant, CallerIsHost: false, Now), CancellationToken.None));

        Assert.Equal(IntegrationErrors.CallerNotAuthorized, ex.Message);
        Assert.Equal(IntegrationStatus.Active, integration.Status);
    }

    // A studio must always be able to turn off a misbehaving sync — Deactivate works from Degraded too,
    // unlike Activate which treats Degraded specially (see above).
    [Fact]
    public async Task Deactivate_WhenDegraded_Succeeds()
    {
        var (tenant, integrations, _, integration) = Seed();
        integration.Activate(Now);
        integration.MarkDegraded("token refresh failed", Now.AddMinutes(1));
        var handler = new DeactivateTenantCalendarSyncHandler(integrations);

        await handler.HandleAsync(new DeactivateTenantCalendarSyncCommand(tenant, CallerIsHost: true, Now.AddMinutes(2)), CancellationToken.None);

        Assert.Equal(IntegrationStatus.Inactive, integration.Status);
    }

    [Fact]
    public async Task Deactivate_ForAnotherTenant_ThrowsTenantIntegrationNotFound()
    {
        var (_, integrations, _, integration) = Seed();
        integration.Activate(Now);
        var handler = new DeactivateTenantCalendarSyncHandler(integrations);
        var otherTenant = TenantId.New();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new DeactivateTenantCalendarSyncCommand(otherTenant, CallerIsHost: true, Now), CancellationToken.None));

        Assert.Equal(IntegrationErrors.TenantIntegrationNotFound, ex.Message);
        Assert.Equal(IntegrationStatus.Active, integration.Status);
    }

    private sealed class StubIntegrationRepository : ITenantIntegrationRepository
    {
        public List<TenantIntegration> Items { get; } = [];

        public Task<IReadOnlyList<TenantIntegration>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<TenantIntegration>)Items.Where(i => i.TenantId == tenantId).ToArray());

        public Task<TenantIntegration?> FindAsync(
            TenantId tenantId, ExternalProvider provider, ExternalCapability capability, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(i =>
                i.TenantId == tenantId && i.Provider == provider && i.Capability == capability));

        public Task AddAsync(TenantIntegration integration, CancellationToken cancellationToken)
        {
            Items.Add(integration);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StubAccountRepository : IExternalAccountRepository
    {
        public List<ExternalAccount> Items { get; } = [];

        public Task<ExternalAccount?> FindConnectedAsync(
            TenantId tenantId, ExternalProvider provider, ExternalCapability capability, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(a =>
                a.TenantId == tenantId && a.Provider == provider && a.Capability == capability && a.IsConnected));

        public Task<ExternalAccount?> FindAsync(
            TenantId tenantId, ExternalProvider provider, ExternalCapability capability, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(a =>
                a.TenantId == tenantId && a.Provider == provider && a.Capability == capability));

        public Task AddAsync(ExternalAccount account, CancellationToken cancellationToken)
        {
            Items.Add(account);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
