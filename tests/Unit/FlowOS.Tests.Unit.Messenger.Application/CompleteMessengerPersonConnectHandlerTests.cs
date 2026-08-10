using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Application;

public sealed class CompleteMessengerPersonConnectHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());
    private static readonly MetaPageId Page = new("page-1");

    [Fact]
    public async Task HandleAsync_NoConnectedPageForSurface_ThrowsPageNotConnected()
    {
        var oauth = new FakeMetaOAuthClient();
        var pages = new FakeMessengerPageConnectionRepository();
        var bindings = new FakeMessengerIdentityBindingRepository();
        var handler = BuildHandler(oauth, pages, bindings);

        var command = new CompleteMessengerPersonConnectCommand(
            Tenant, Actor, MessengerSurface.Facebook, "auth-code", "https://flowos.example/connect/messenger/facebook/callback");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(command, CancellationToken.None));
        Assert.Equal("messenger.page_not_connected", ex.Message);
        Assert.Empty(bindings.Added);
    }

    [Fact]
    public async Task HandleAsync_ConnectedPage_ExchangesCodeAndCreatesActiveBinding()
    {
        var oauth = new FakeMetaOAuthClient
        {
            TokenResult = new MetaOAuthTokenResult("access-token-1", 3600),
            ProfileResult = new MetaProfileResult("meta-user-1", "Ada Lovelace", "en_US"),
        };
        var pages = new FakeMessengerPageConnectionRepository();
        pages.Connected[(Tenant, MessengerSurface.Facebook)] =
            MessengerPageConnection.Connect(Tenant, Page, MessengerSurface.Facebook, "page-token", DateTimeOffset.UtcNow);
        var bindings = new FakeMessengerIdentityBindingRepository();
        var handler = BuildHandler(oauth, pages, bindings);

        var redirectUri = "https://flowos.example/connect/messenger/facebook/callback";
        var command = new CompleteMessengerPersonConnectCommand(Tenant, Actor, MessengerSurface.Facebook, "auth-code", redirectUri);

        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal("auth-code", oauth.ExchangedCode);
        Assert.Equal(redirectUri, oauth.ExchangedRedirectUri);
        Assert.Equal("access-token-1", oauth.ProfileRequestedForToken);

        var added = Assert.Single(bindings.Added);
        Assert.Equal(Actor, added.ActorId);
        Assert.Equal(MessengerSurface.Facebook, added.Surface);
        Assert.Equal(Page, added.PageId);
        Assert.Equal("meta-user-1", added.PageScopedUserId);
        Assert.Equal("Ada Lovelace", added.DisplayName);
        Assert.Equal(MessengerBindingStatus.Active, added.Status);
    }

    [Fact]
    public async Task HandleAsync_ActorAlreadyActiveOnPage_ThrowsAlreadyActive()
    {
        var oauth = new FakeMetaOAuthClient
        {
            TokenResult = new MetaOAuthTokenResult("access-token-1", 3600),
            ProfileResult = new MetaProfileResult("meta-user-1", "Ada Lovelace", null),
        };
        var pages = new FakeMessengerPageConnectionRepository();
        pages.Connected[(Tenant, MessengerSurface.Facebook)] =
            MessengerPageConnection.Connect(Tenant, Page, MessengerSurface.Facebook, "page-token", DateTimeOffset.UtcNow);
        var bindings = new FakeMessengerIdentityBindingRepository();
        bindings.Active[(Tenant, Actor, Page, MessengerSurface.Facebook)] =
            MessengerIdentityBinding.CreateActive(Tenant, Page, "meta-user-1", MessengerSurface.Facebook, Actor, "Ada", null);
        var handler = BuildHandler(oauth, pages, bindings);

        var command = new CompleteMessengerPersonConnectCommand(
            Tenant, Actor, MessengerSurface.Facebook, "auth-code", "https://flowos.example/connect/messenger/facebook/callback");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(command, CancellationToken.None));
        Assert.Equal("messenger.binding.already_active", ex.Message);
    }

    private static CompleteMessengerPersonConnectHandler BuildHandler(
        IMetaOAuthClient oauth, IMessengerPageConnectionRepository pages, IMessengerIdentityBindingRepository bindings)
        => new(oauth, pages, new CreateActiveMessengerIdentityBindingHandler(bindings));

    private sealed class FakeMetaOAuthClient : IMetaOAuthClient
    {
        public MetaOAuthTokenResult TokenResult { get; set; } = new("token", 3600);
        public MetaProfileResult ProfileResult { get; set; } = new("id", null, null);
        public string? ExchangedCode { get; private set; }
        public string? ExchangedRedirectUri { get; private set; }
        public string? ProfileRequestedForToken { get; private set; }

        public Task<MetaOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
        {
            ExchangedCode = code;
            ExchangedRedirectUri = redirectUri;
            return Task.FromResult(TokenResult);
        }

        public Task<MetaProfileResult> GetProfileAsync(string userAccessToken, CancellationToken cancellationToken)
        {
            ProfileRequestedForToken = userAccessToken;
            return Task.FromResult(ProfileResult);
        }
    }

    private sealed class FakeMessengerPageConnectionRepository : IMessengerPageConnectionRepository
    {
        public Dictionary<(TenantId, MessengerSurface), MessengerPageConnection> Connected { get; } = [];

        public Task<MessengerPageConnection?> FindAsync(
            TenantId tenantId, MetaPageId pageId, MessengerSurface surface, CancellationToken cancellationToken)
            => Task.FromResult(Connected.TryGetValue((tenantId, surface), out var c) ? c : null);

        public Task<MessengerPageConnection?> FindConnectedByTenantAsync(
            TenantId tenantId, MessengerSurface surface, CancellationToken cancellationToken)
            => Task.FromResult(Connected.TryGetValue((tenantId, surface), out var c) ? c : null);

        public Task AddAsync(MessengerPageConnection connection, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeMessengerIdentityBindingRepository : IMessengerIdentityBindingRepository
    {
        public Dictionary<(TenantId, PlatformActorId, MetaPageId, MessengerSurface), MessengerIdentityBinding> Active { get; } = [];
        public List<MessengerIdentityBinding> Added { get; } = [];

        public Task<MessengerIdentityBinding?> FindAsync(
            TenantId tenantId, MetaPageId pageId, MessengerSurface surface, string pageScopedUserId,
            CancellationToken cancellationToken)
            => Task.FromResult<MessengerIdentityBinding?>(null);

        public Task<MessengerIdentityBinding?> FindActiveByActorIdAsync(
            TenantId tenantId, PlatformActorId actorId, MetaPageId pageId, MessengerSurface surface,
            CancellationToken cancellationToken)
            => Task.FromResult(Active.TryGetValue((tenantId, actorId, pageId, surface), out var b) ? b : null);

        public Task<IReadOnlyList<MessengerIdentityBinding>> FindAllForActorAsync(
            TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<MessengerIdentityBinding>>([]);

        public Task AddAsync(MessengerIdentityBinding binding, CancellationToken cancellationToken)
        {
            Added.Add(binding);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
