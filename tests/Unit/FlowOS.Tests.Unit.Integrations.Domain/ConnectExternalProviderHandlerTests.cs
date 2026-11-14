using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;
using FlowOS.Modules.Integrations.Domain.OAuth;
using FlowOS.Modules.Integrations.Infrastructure.Logging;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

public sealed class ConnectExternalProviderHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();

    // #3173 — StubOAuthStateStore (production code) was replaced by the durable
    // PersistedOAuthStateStore; this handler test only needs a working IOAuthStateStore, not the
    // persistence detail, so it gets its own minimal in-memory double rather than reaching into
    // Infrastructure for an EF-backed one. PersistedOAuthStateStore itself is covered by
    // PersistedOAuthStateStoreTests (Integrations.Infrastructure).
    private sealed class StubOAuthStateStore : IOAuthStateStore
    {
        private readonly Dictionary<string, OAuthState> _states = [];

        public Task StoreAsync(OAuthState state, CancellationToken cancellationToken)
        {
            _states[state.Value] = state;
            return Task.CompletedTask;
        }

        public Task<OAuthState?> ConsumeAsync(string stateValue, CancellationToken cancellationToken)
        {
            _states.Remove(stateValue, out var state);
            return Task.FromResult(state);
        }
    }

    private sealed class StubAccountRepository : IExternalAccountRepository
    {
        private readonly List<ExternalAccount> _accounts = [];
        public IReadOnlyList<ExternalAccount> Added => _accounts;

        public Task<ExternalAccount?> FindConnectedAsync(TenantId t, ExternalProvider p, ExternalCapability c, CancellationToken ct)
            => Task.FromResult(_accounts.FirstOrDefault(a => a.TenantId == t && a.Provider == p && a.Capability == c && a.IsConnected));

        public Task<ExternalAccount?> FindAsync(TenantId t, ExternalProvider p, ExternalCapability c, CancellationToken ct)
            => Task.FromResult(_accounts.FirstOrDefault(a => a.TenantId == t && a.Provider == p && a.Capability == c));

        public Task AddAsync(ExternalAccount account, CancellationToken ct) { _accounts.Add(account); return Task.CompletedTask; }
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class StubIntegrationRepository : ITenantIntegrationRepository
    {
        public List<TenantIntegration> Items { get; } = [];

        public Task<IReadOnlyList<TenantIntegration>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<TenantIntegration>)Items.Where(i => i.TenantId == tenantId).ToList());

        public Task<TenantIntegration?> FindAsync(TenantId t, ExternalProvider p, ExternalCapability c, CancellationToken ct)
            => Task.FromResult(Items.FirstOrDefault(i => i.TenantId == t && i.Provider == p && i.Capability == c));

        public Task AddAsync(TenantIntegration integration, CancellationToken ct) { Items.Add(integration); return Task.CompletedTask; }
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class NoOpEncryption : ICredentialEncryptionService
    {
        public string Encrypt(string plaintext, TenantId tenantId) => $"enc:{plaintext}";
        public string Decrypt(string ciphertext, TenantId tenantId) => ciphertext.Replace("enc:", "");
    }

    private static ConnectExternalProviderHandler BuildHandler(
        StubAccountRepository repo,
        StubOAuthStateStore stateStore,
        InMemoryIntegrationEventLogger logger,
        StubIntegrationRepository? integrations = null)
        => new(repo, integrations ?? new StubIntegrationRepository(), stateStore, logger, new NoOpEncryption());

    [Fact]
    public async Task HandleAsync_WithValidState_CreatesConnectedAccount()
    {
        var repo = new StubAccountRepository();
        var stateStore = new StubOAuthStateStore();
        var logger = new InMemoryIntegrationEventLogger();
        var handler = BuildHandler(repo, stateStore, logger);

        var state = OAuthState.Generate(TimeSpan.FromMinutes(10));
        await stateStore.StoreAsync(state, CancellationToken.None);

        var command = new ConnectExternalProviderCommand(
            Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
            state.Value, "g-user-123", "raw-access-token", "raw-refresh-token", Now.AddHours(1), Guid.NewGuid(), Now);

        var account = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Single(repo.Added);
        Assert.True(account.IsConnected);
        Assert.Equal("enc:raw-access-token", account.AccessTokenRef);
        Assert.Equal(1, account.CredentialVersion);
        Assert.Single(logger.Log);
        Assert.Equal(IntegrationEventTypes.Connected, logger.Log[0].EventType);
    }

    [Fact]
    public async Task HandleAsync_WithInvalidState_ThrowsAndLogsFailure()
    {
        var repo = new StubAccountRepository();
        var stateStore = new StubOAuthStateStore();
        var logger = new InMemoryIntegrationEventLogger();
        var handler = BuildHandler(repo, stateStore, logger);

        var command = new ConnectExternalProviderCommand(
            Tenant, ExternalProvider.Google, ExternalCapability.SocialLogin,
            "invalid-state", "g-user-123", "token", null, null, Guid.NewGuid(), Now);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(command, CancellationToken.None));

        Assert.Equal(IntegrationErrors.OAuthStateInvalid, ex.Message);
        Assert.Single(logger.Log);
        Assert.Equal(IntegrationErrors.OAuthStateInvalid, logger.Log[0].ErrorCode);
    }

    [Fact]
    public async Task HandleAsync_WithExpiredState_ThrowsAndLogsFailure()
    {
        var repo = new StubAccountRepository();
        var stateStore = new StubOAuthStateStore();
        var logger = new InMemoryIntegrationEventLogger();
        var handler = BuildHandler(repo, stateStore, logger);

        var expiredState = new OAuthState("expired-state", Now.AddMinutes(-1));
        await stateStore.StoreAsync(expiredState, CancellationToken.None);

        var command = new ConnectExternalProviderCommand(
            Tenant, ExternalProvider.Meta, ExternalCapability.Messaging,
            "expired-state", "ref", "token", null, null, Guid.NewGuid(), Now);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(command, CancellationToken.None));

        Assert.Equal(IntegrationErrors.OAuthStateExpired, ex.Message);
        Assert.Single(logger.Log);
        Assert.Equal(IntegrationErrors.OAuthStateExpired, logger.Log[0].ErrorCode);
    }

    [Fact]
    public async Task HandleAsync_StateIsConsumedAfterUse()
    {
        var repo = new StubAccountRepository();
        var stateStore = new StubOAuthStateStore();
        var logger = new InMemoryIntegrationEventLogger();
        var handler = BuildHandler(repo, stateStore, logger);

        var state = OAuthState.Generate(TimeSpan.FromMinutes(10));
        await stateStore.StoreAsync(state, CancellationToken.None);

        var command = new ConnectExternalProviderCommand(
            Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
            state.Value, "g-123", "token", null, null, Guid.NewGuid(), Now);

        await handler.HandleAsync(command, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(command, CancellationToken.None));
        Assert.Equal(IntegrationErrors.OAuthStateInvalid, ex.Message);
    }

    [Fact]
    public async Task HandleAsync_ConnectingStudioCalendar_CreatesAndActivatesTheIntegration()
    {
        var integrations = new StubIntegrationRepository();
        var stateStore = new StubOAuthStateStore();
        var handler = BuildHandler(new StubAccountRepository(), stateStore, new InMemoryIntegrationEventLogger(), integrations);
        var state = OAuthState.Generate(TimeSpan.FromMinutes(10));
        await stateStore.StoreAsync(state, CancellationToken.None);

        await handler.HandleAsync(new ConnectExternalProviderCommand(
            Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
            state.Value, "g-1", "token", null, null, Guid.NewGuid(), Now, UsesAppCalendar: true), CancellationToken.None);

        var integration = Assert.Single(integrations.Items);
        Assert.True(integration.IsEnabled);
        Assert.Equal(IntegrationStatus.Active, integration.Status);
    }

    [Fact]
    public async Task HandleAsync_ReconnectingStudioCalendar_ReactivatesTheSameIntegration()
    {
        var integrations = new StubIntegrationRepository();
        var stateStore = new StubOAuthStateStore();
        var handler = BuildHandler(new StubAccountRepository(), stateStore, new InMemoryIntegrationEventLogger(), integrations);

        for (var i = 0; i < 2; i++)
        {
            var state = OAuthState.Generate(TimeSpan.FromMinutes(10));
            await stateStore.StoreAsync(state, CancellationToken.None);
            await handler.HandleAsync(new ConnectExternalProviderCommand(
                Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
                state.Value, "g-1", "token", null, null, Guid.NewGuid(), Now), CancellationToken.None);
            if (i == 0)
                integrations.Items[0].Deactivate(Now);
        }

        var integration = Assert.Single(integrations.Items);
        Assert.True(integration.IsEnabled);
    }

    [Fact]
    public async Task HandleAsync_ConnectingBusinessProfile_CreatesAndActivatesItsOwnIntegration()
    {
        var integrations = new StubIntegrationRepository();
        var stateStore = new StubOAuthStateStore();
        var handler = BuildHandler(new StubAccountRepository(), stateStore, new InMemoryIntegrationEventLogger(), integrations);
        var state = OAuthState.Generate(TimeSpan.FromMinutes(10));
        await stateStore.StoreAsync(state, CancellationToken.None);

        await handler.HandleAsync(new ConnectExternalProviderCommand(
            Tenant, ExternalProvider.Google, ExternalCapability.BusinessProfile,
            state.Value, "g-1", "token", null, null, Guid.NewGuid(), Now), CancellationToken.None);

        var integration = Assert.Single(integrations.Items);
        Assert.Equal(ExternalCapability.BusinessProfile, integration.Capability);
        Assert.True(integration.IsEnabled);
        Assert.Equal(IntegrationStatus.Active, integration.Status);
    }

    [Fact]
    public async Task HandleAsync_ConnectingSignIn_CreatesNoTenantIntegration()
    {
        var integrations = new StubIntegrationRepository();
        var stateStore = new StubOAuthStateStore();
        var handler = BuildHandler(new StubAccountRepository(), stateStore, new InMemoryIntegrationEventLogger(), integrations);
        var state = OAuthState.Generate(TimeSpan.FromMinutes(10));
        await stateStore.StoreAsync(state, CancellationToken.None);

        await handler.HandleAsync(new ConnectExternalProviderCommand(
            Tenant, ExternalProvider.Google, ExternalCapability.SocialLogin,
            state.Value, "g-1", "token", null, null, Guid.NewGuid(), Now), CancellationToken.None);

        Assert.Empty(integrations.Items);
    }
}
