using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Registry;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.ValueObjects;
using FlowOS.Modules.Integrations.Infrastructure.Logging;
using FlowOS.Modules.Integrations.Infrastructure.Registry;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Admin;
using System.Security.Claims;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

public sealed class TenantIntegrationAdminStatusTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task HandleAsync_ReturnsTenantScopedStatusAndDiagnostics()
    {
        var tenant = TenantId.New();
        var otherTenant = TenantId.New();
        var repo = new StubIntegrationRepository();
        var logger = new InMemoryIntegrationEventLogger();
        var handler = new TenantIntegrationAdminStatusQueryHandler(repo, BuildRegistry(), logger);

        var own = TenantIntegration.Create(tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, Guid.NewGuid(), Now);
        own.Activate(Now.AddMinutes(5));
        var other = TenantIntegration.Create(otherTenant, ExternalProvider.Meta, ExternalCapability.Messaging, Guid.NewGuid(), Now);
        other.RecordError("other tenant failure", Now.AddMinutes(10));
        repo.Items.Add(own);
        repo.Items.Add(other);

        var result = await handler.HandleAsync(
            new GetTenantIntegrationAdminStatusQuery(tenant, Now.AddMinutes(30)),
            CancellationToken.None);

        var ownItem = Assert.Single(result.Integrations, i => i.Provider == "Google" && i.Capability == "CalendarSync");
        Assert.True(ownItem.IsConfigured);
        Assert.True(ownItem.IsCapabilityEnabled);
        Assert.True(ownItem.CanRevoke);
        Assert.Equal("Active", ownItem.ConnectionStatus);
        Assert.Equal(Now.AddMinutes(5), ownItem.LastSyncAt);
        Assert.DoesNotContain(result.Integrations, i => i.LastError == "other tenant failure");
        Assert.Single(logger.Log);
        Assert.Equal(IntegrationEventTypes.TenantIntegrationViewed, logger.Log[0].EventType);
        Assert.Equal(tenant, logger.Log[0].TenantId);
    }

    [Fact]
    public async Task HandleAsync_ExposesCapabilityDisabledState()
    {
        var repo = new StubIntegrationRepository();
        var handler = new TenantIntegrationAdminStatusQueryHandler(repo, BuildRegistry(), new InMemoryIntegrationEventLogger());

        var result = await handler.HandleAsync(
            new GetTenantIntegrationAdminStatusQuery(TenantId.New(), Now),
            CancellationToken.None);

        var disabledCapability = Assert.Single(result.Integrations, i => i.Provider == "Google" && i.Capability == "Analytics");
        Assert.False(disabledCapability.IsCapabilityEnabled);
        Assert.False(disabledCapability.IsConfigured);
        Assert.False(disabledCapability.CanRevoke);
    }

    [Fact]
    public void AdminStatusDto_DoesNotExposeTokenSecretOrCredentialFields()
    {
        var exposedNames = typeof(TenantIntegrationAdminItem)
            .GetProperties()
            .Select(p => p.Name)
            .ToArray();

        Assert.DoesNotContain(exposedNames, name => name.Contains("Token", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(exposedNames, name => name.Contains("Secret", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(exposedNames, name => name.Contains("Credential", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CanManageTenantIntegrations_AllowsOnlyHostFacet()
    {
        Assert.True(TenantIntegrationAdminEndpoints.CanManageTenantIntegrations(BuildPrincipal(FlowOSRoles.Host)));
        Assert.False(TenantIntegrationAdminEndpoints.CanManageTenantIntegrations(BuildPrincipal(FlowOSRoles.Teacher)));
        Assert.False(TenantIntegrationAdminEndpoints.CanManageTenantIntegrations(BuildPrincipal(FlowOSRoles.Student)));
        Assert.False(TenantIntegrationAdminEndpoints.CanManageTenantIntegrations(new ClaimsPrincipal()));
    }

    [Fact]
    public void TryGetTenantId_RequiresTenantClaim()
    {
        var tenantId = TenantId.New();
        var principal = BuildPrincipal(FlowOSRoles.Host, tenantId);

        var parsed = TenantIntegrationAdminEndpoints.TryGetTenantId(principal, out var result);

        Assert.True(parsed);
        Assert.Equal(tenantId, result);
        Assert.False(TenantIntegrationAdminEndpoints.TryGetTenantId(BuildPrincipal(FlowOSRoles.Host), out _));
    }

    [Fact]
    public async Task DisableAsync_RevokeWorkflowDisablesIntegrationAndClearsCredentials()
    {
        var tenant = TenantId.New();
        var integrationRepo = new StubIntegrationRepository();
        var accountRepo = new StubAccountRepository();
        var logger = new InMemoryIntegrationEventLogger();
        var handler = new DisableTenantIntegrationHandler(integrationRepo, accountRepo, new StubCalendarSyncRecordRepository(), logger);

        var integration = TenantIntegration.Create(tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, Guid.NewGuid(), Now);
        integration.Activate(Now);
        integrationRepo.Items.Add(integration);

        var account = ExternalAccount.Connect(
            tenant,
            ExternalProvider.Google,
            ExternalCapability.CalendarSync,
            "google-account",
            "encrypted-access-token",
            "encrypted-refresh-token",
            Now.AddHours(1),
            Guid.NewGuid(),
            Now);
        accountRepo.Items.Add(account);

        var disabled = await handler.HandleAsync(
            new DisableTenantIntegrationCommand(tenant, ExternalProvider.Google, ExternalCapability.CalendarSync, Now.AddMinutes(20)),
            CancellationToken.None);

        Assert.True(disabled);
        Assert.False(integration.IsEnabled);
        Assert.Equal(IntegrationStatus.Inactive, integration.Status);
        Assert.False(account.IsConnected);
        Assert.Equal(string.Empty, account.AccessTokenRef);
        Assert.Null(account.RefreshTokenRef);
        Assert.Equal(IntegrationEventTypes.TenantIntegrationDisabled, Assert.Single(logger.Log).EventType);
    }

    [Fact]
    public async Task DisableAsync_CrossTenantCommandDoesNotMutateOwnerIntegration()
    {
        var ownerTenant = TenantId.New();
        var otherTenant = TenantId.New();
        var integrationRepo = new StubIntegrationRepository();
        var handler = new DisableTenantIntegrationHandler(
            integrationRepo,
            new StubAccountRepository(),
            new StubCalendarSyncRecordRepository(),
            new InMemoryIntegrationEventLogger());

        var integration = TenantIntegration.Create(ownerTenant, ExternalProvider.Meta, ExternalCapability.Messaging, Guid.NewGuid(), Now);
        integration.Activate(Now);
        integrationRepo.Items.Add(integration);

        var disabled = await handler.HandleAsync(
            new DisableTenantIntegrationCommand(otherTenant, ExternalProvider.Meta, ExternalCapability.Messaging, Now.AddMinutes(20)),
            CancellationToken.None);

        Assert.False(disabled);
        Assert.True(integration.IsEnabled);
        Assert.Equal(IntegrationStatus.Active, integration.Status);
    }

    private static IProviderCapabilityRegistry BuildRegistry()
        => new ProviderCapabilityRegistry(new StaticIntegrationFeatureFlags());

    private static ClaimsPrincipal BuildPrincipal(string role, TenantId? tenantId = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(ClaimTypes.Role, role),
        };

        if (tenantId is not null)
        {
            claims.Add(new Claim("tenant_id", tenantId.Value.ToString()));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private sealed class StubIntegrationRepository : ITenantIntegrationRepository
    {
        public List<TenantIntegration> Items { get; } = [];

        public Task<IReadOnlyList<TenantIntegration>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<TenantIntegration>)Items.Where(i => i.TenantId == tenantId).ToArray());

        public Task<TenantIntegration?> FindAsync(
            TenantId tenantId,
            ExternalProvider provider,
            ExternalCapability capability,
            CancellationToken cancellationToken)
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
            TenantId tenantId,
            ExternalProvider provider,
            ExternalCapability capability,
            CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(a =>
                a.TenantId == tenantId && a.Provider == provider && a.Capability == capability && a.IsConnected));

        public Task<ExternalAccount?> FindAsync(
            TenantId tenantId,
            ExternalProvider provider,
            ExternalCapability capability,
            CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(a =>
                a.TenantId == tenantId && a.Provider == provider && a.Capability == capability));

        public Task AddAsync(ExternalAccount account, CancellationToken cancellationToken)
        {
            Items.Add(account);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StubCalendarSyncRecordRepository : ITenantCalendarSyncRecordRepository
    {
        public List<TenantCalendarSyncRecord> Items { get; } = [];

        public Task<TenantCalendarSyncRecord?> FindAsync(TenantId tenantId, Guid sessionId, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(r => r.TenantId == tenantId && r.SessionId == sessionId));

        public Task<IReadOnlyList<TenantCalendarSyncRecord>> ListActiveByTenantIntegrationAsync(
            TenantIntegrationId tenantIntegrationId, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<TenantCalendarSyncRecord>)Items
                .Where(r => r.TenantIntegrationId == tenantIntegrationId && r.State != CalendarSyncState.Deleted)
                .ToArray());

        public Task<IReadOnlyList<TenantCalendarSyncRecord>> GetRetryEligibleAsync(DateTimeOffset now, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<TenantCalendarSyncRecord>)Items
                .Where(r => r.State == CalendarSyncState.Failed && r.NextRetryAtUtc is not null && r.NextRetryAtUtc <= now)
                .ToArray());

        public Task AddAsync(TenantCalendarSyncRecord record, CancellationToken cancellationToken)
        {
            Items.Add(record);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
