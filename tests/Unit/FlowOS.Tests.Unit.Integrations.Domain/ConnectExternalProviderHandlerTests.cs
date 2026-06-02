using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;
using FlowOS.Modules.Integrations.Domain.OAuth;
using FlowOS.Modules.Integrations.Infrastructure.Logging;
using FlowOS.Modules.Integrations.Infrastructure.OAuth;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

public sealed class ConnectExternalProviderHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();

    private sealed class StubAccountRepository : IExternalAccountRepository
    {
        private readonly List<ExternalAccount> _accounts = [];
        public IReadOnlyList<ExternalAccount> Added => _accounts;

        public Task<ExternalAccount?> FindConnectedAsync(TenantId t, ExternalProvider p, ExternalCapability c, CancellationToken ct)
            => Task.FromResult(_accounts.FirstOrDefault(a => a.TenantId == t && a.Provider == p && a.Capability == c && a.IsConnected));

        public Task AddAsync(ExternalAccount account, CancellationToken ct) { _accounts.Add(account); return Task.CompletedTask; }
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    [Fact]
    public async Task HandleAsync_WithValidState_CreatesConnectedAccount()
    {
        var repo = new StubAccountRepository();
        var stateStore = new InMemoryOAuthStateStore();
        var logger = new InMemoryIntegrationEventLogger();
        var handler = new ConnectExternalProviderHandler(repo, stateStore, logger);

        var state = OAuthState.Generate(TimeSpan.FromMinutes(10));
        await stateStore.StoreAsync(state, CancellationToken.None);

        var command = new ConnectExternalProviderCommand(
            Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
            state.Value, "g-user-123", "token-ref", "refresh-ref", Now.AddHours(1), Guid.NewGuid(), Now);

        var account = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Single(repo.Added);
        Assert.True(account.IsConnected);
        Assert.Empty(logger.Log);
    }

    [Fact]
    public async Task HandleAsync_WithInvalidState_ThrowsAndLogsFailure()
    {
        var repo = new StubAccountRepository();
        var stateStore = new InMemoryOAuthStateStore();
        var logger = new InMemoryIntegrationEventLogger();
        var handler = new ConnectExternalProviderHandler(repo, stateStore, logger);

        var command = new ConnectExternalProviderCommand(
            Tenant, ExternalProvider.Google, ExternalCapability.SocialLogin,
            "invalid-state", "g-user-123", "token", null, null, Guid.NewGuid(), Now);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(command, CancellationToken.None));

        Assert.Equal(IntegrationErrors.OAuthStateInvalid, ex.Message);
        Assert.Single(logger.Log);
        Assert.Equal(IntegrationErrors.OAuthStateInvalid, logger.Log[0].Item4);
    }

    [Fact]
    public async Task HandleAsync_WithExpiredState_ThrowsAndLogsFailure()
    {
        var repo = new StubAccountRepository();
        var stateStore = new InMemoryOAuthStateStore();
        var logger = new InMemoryIntegrationEventLogger();
        var handler = new ConnectExternalProviderHandler(repo, stateStore, logger);

        var expiredState = new OAuthState("expired-state", Now.AddMinutes(-1));
        await stateStore.StoreAsync(expiredState, CancellationToken.None);

        var command = new ConnectExternalProviderCommand(
            Tenant, ExternalProvider.Meta, ExternalCapability.Messaging,
            "expired-state", "ref", "token", null, null, Guid.NewGuid(), Now);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(command, CancellationToken.None));

        Assert.Equal(IntegrationErrors.OAuthStateExpired, ex.Message);
        Assert.Single(logger.Log);
    }

    [Fact]
    public async Task HandleAsync_StateIsConsumedAfterUse()
    {
        var repo = new StubAccountRepository();
        var stateStore = new InMemoryOAuthStateStore();
        var logger = new InMemoryIntegrationEventLogger();
        var handler = new ConnectExternalProviderHandler(repo, stateStore, logger);

        var state = OAuthState.Generate(TimeSpan.FromMinutes(10));
        await stateStore.StoreAsync(state, CancellationToken.None);

        var command = new ConnectExternalProviderCommand(
            Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
            state.Value, "g-123", "token", null, null, Guid.NewGuid(), Now);

        await handler.HandleAsync(command, CancellationToken.None);

        // Second use of same state should fail (consumed)
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(command, CancellationToken.None));
        Assert.Equal(IntegrationErrors.OAuthStateInvalid, ex.Message);
    }
}
