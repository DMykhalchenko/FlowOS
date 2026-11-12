using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Security;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Application;

public sealed class CompleteMessengerPageConnectHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());

    [Fact]
    public async Task HandleAsync_AdminManagesNoPage_ThrowsNoPagesAvailable()
    {
        var oauth = new FakeMetaOAuthClient
        {
            TokenResult = new MetaOAuthTokenResult("user-token", 3600),
            Pages = [],
        };
        var pages = new FakeMessengerPageConnectionRepository();
        var handler = BuildHandler(oauth, new FakeCredentialEncryptionService(), pages);

        var command = new CompleteMessengerPageConnectCommand(
            Tenant, MessengerSurface.Facebook, "auth-code", "https://flowos.example/connect/messenger-page/facebook/callback");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(command, CancellationToken.None));
        Assert.Equal("messenger.no_pages_available", ex.Message);
        Assert.Empty(pages.Added);
    }

    [Theory]
    [InlineData(null, "messenger.no_pages_available")]
    [InlineData("public_profile", "messenger.no_pages.permission_not_granted")]
    [InlineData("pages_show_list", "messenger.no_pages.no_direct_role")]
    public async Task HandleAsync_NoPages_NamesTheCauseFromTheGrantedPermissions(string? granted, string expectedKey)
    {
        var oauth = new FakeMetaOAuthClient
        {
            TokenResult = new MetaOAuthTokenResult("user-token", 3600),
            Pages = [],
            GrantedPermissions = granted is null ? null : [granted],
        };
        var handler = BuildHandler(oauth, new FakeCredentialEncryptionService(), new FakeMessengerPageConnectionRepository());

        var command = new CompleteMessengerPageConnectCommand(
            Tenant, MessengerSurface.Facebook, "auth-code", "https://flowos.example/connect/messenger-page/facebook/callback");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(command, CancellationToken.None));
        Assert.Equal(expectedKey, ex.Message);
    }

    [Theory]
    [InlineData(MessengerSurface.Facebook, null)]
    [InlineData(MessengerSurface.Instagram, "studio_sakura")]
    public async Task HandleAsync_StoresThePageNameAndOnlyForInstagramTheUsername(MessengerSurface surface, string? expectedUsername)
    {
        var oauth = new FakeMetaOAuthClient
        {
            TokenResult = new MetaOAuthTokenResult("user-token", 3600),
            Pages = [new MetaPageResult("page-1", "Studio Sakura", "plaintext-page-token-1")],
            InstagramUsername = "studio_sakura",
        };
        var pages = new FakeMessengerPageConnectionRepository();
        var handler = BuildHandler(oauth, new FakeCredentialEncryptionService(), pages);

        await handler.HandleAsync(
            new CompleteMessengerPageConnectCommand(Tenant, surface, "auth-code", "https://flowos.example/cb"), CancellationToken.None);

        var added = Assert.Single(pages.Added);
        Assert.Equal("Studio Sakura", added.PageName);
        Assert.Equal(expectedUsername, added.Username);
    }

    [Fact]
    public async Task HandleAsync_AdminManagesPages_ConnectsTheFirstOneWithAnEncryptedToken()
    {
        var oauth = new FakeMetaOAuthClient
        {
            TokenResult = new MetaOAuthTokenResult("user-token", 3600),
            Pages =
            [
                new MetaPageResult("page-1", "Studio Sakura", "plaintext-page-token-1"),
                new MetaPageResult("page-2", "Studio Annex", "plaintext-page-token-2"),
            ],
        };
        var pages = new FakeMessengerPageConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        var handler = BuildHandler(oauth, encryption, pages);

        var redirectUri = "https://flowos.example/connect/messenger-page/facebook/callback";
        var command = new CompleteMessengerPageConnectCommand(Tenant, MessengerSurface.Facebook, "auth-code", redirectUri);

        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal("auth-code", oauth.ExchangedCode);
        Assert.Equal(redirectUri, oauth.ExchangedRedirectUri);
        Assert.Equal("user-token", oauth.PagesRequestedForToken);

        var added = Assert.Single(pages.Added);
        Assert.Equal(new MetaPageId("page-1"), added.PageId);
        Assert.Equal(MessengerSurface.Facebook, added.Surface);
        Assert.Equal(MessengerPageConnectionStatus.Connected, added.Status);
        Assert.NotEqual("plaintext-page-token-1", added.PageAccessToken);
        Assert.Equal("plaintext-page-token-1", encryption.Decrypt(added.PageAccessToken, Tenant));
    }

    [Fact]
    public async Task HandleAsync_ReconnectingAnExistingPage_ReconnectsRatherThanDuplicating()
    {
        var oauth = new FakeMetaOAuthClient
        {
            TokenResult = new MetaOAuthTokenResult("user-token", 3600),
            Pages = [new MetaPageResult("page-1", "Studio Sakura", "new-plaintext-token")],
        };
        var pages = new FakeMessengerPageConnectionRepository();
        var existing = MessengerPageConnection.Connect(
            Tenant, new MetaPageId("page-1"), MessengerSurface.Facebook, "old-encrypted-token", DateTimeOffset.UtcNow.AddDays(-30));
        pages.Existing[(Tenant, new MetaPageId("page-1"), MessengerSurface.Facebook)] = existing;
        var handler = BuildHandler(oauth, new FakeCredentialEncryptionService(), pages);

        var command = new CompleteMessengerPageConnectCommand(
            Tenant, MessengerSurface.Facebook, "auth-code", "https://flowos.example/connect/messenger-page/facebook/callback");

        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Empty(pages.Added);
        Assert.Equal(MessengerPageConnectionStatus.Connected, existing.Status);
        Assert.NotEqual("old-encrypted-token", existing.PageAccessToken);
    }

    private static CompleteMessengerPageConnectHandler BuildHandler(
        IMetaOAuthClient oauth, ICredentialEncryptionService encryption, IMessengerPageConnectionRepository pages)
        => new(oauth, encryption, new ConnectMessengerPageHandler(pages));

    private sealed class FakeMetaOAuthClient : IMetaOAuthClient
    {
        public MetaOAuthTokenResult TokenResult { get; set; } = new("token", 3600);
        public MetaProfileResult ProfileResult { get; set; } = new("id", null, null);
        public IReadOnlyList<MetaPageResult> Pages { get; set; } = [];
        public string? ExchangedCode { get; private set; }
        public string? ExchangedRedirectUri { get; private set; }
        public string? PagesRequestedForToken { get; private set; }
        public IReadOnlyList<string>? GrantedPermissions { get; set; }
        public string? InstagramUsername { get; set; }

        public Task<MetaOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
        {
            ExchangedCode = code;
            ExchangedRedirectUri = redirectUri;
            return Task.FromResult(TokenResult);
        }

        public Task<MetaProfileResult> GetProfileAsync(string userAccessToken, CancellationToken cancellationToken)
            => Task.FromResult(ProfileResult);

        public Task<IReadOnlyList<MetaPageResult>> GetPagesAsync(string userAccessToken, CancellationToken cancellationToken)
        {
            PagesRequestedForToken = userAccessToken;
            return Task.FromResult(Pages);
        }

        public Task<IReadOnlyList<string>?> GetGrantedPermissionsAsync(string userAccessToken, CancellationToken cancellationToken)
            => Task.FromResult(GrantedPermissions);

        public Task<string?> GetInstagramUsernameAsync(string pageId, string pageAccessToken, CancellationToken cancellationToken)
            => Task.FromResult(InstagramUsername);
    }

    // Reversible, deterministic stand-in — proves the handler routes through encryption at all
    // without depending on DataProtection's real key ring.
    private sealed class FakeCredentialEncryptionService : ICredentialEncryptionService
    {
        public string Encrypt(string plaintext, TenantId tenantId) => $"enc:{tenantId.Value}:{plaintext}";

        public string Decrypt(string ciphertext, TenantId tenantId)
        {
            var prefix = $"enc:{tenantId.Value}:";
            return ciphertext.StartsWith(prefix, StringComparison.Ordinal) ? ciphertext[prefix.Length..] : ciphertext;
        }
    }

    private sealed class FakeMessengerPageConnectionRepository : IMessengerPageConnectionRepository
    {
        public Dictionary<(TenantId, MetaPageId, MessengerSurface), MessengerPageConnection> Existing { get; } = [];
        public List<MessengerPageConnection> Added { get; } = [];

        public Task<MessengerPageConnection?> FindAsync(
            TenantId tenantId, MetaPageId pageId, MessengerSurface surface, CancellationToken cancellationToken)
            => Task.FromResult(Existing.TryGetValue((tenantId, pageId, surface), out var c) ? c : null);

        public Task<MessengerPageConnection?> FindConnectedByTenantAsync(
            TenantId tenantId, MessengerSurface surface, CancellationToken cancellationToken)
            => Task.FromResult<MessengerPageConnection?>(null);

        // #3858's inbound-webhook lookup: resolves the tenant FROM the page, so it is deliberately not
        // tenant-scoped. Matches on page+surface across every stored connection.
        public Task<MessengerPageConnection?> FindByPageIdAcrossTenantsAsync(
            MetaPageId pageId, MessengerSurface surface, CancellationToken cancellationToken)
            => Task.FromResult(Existing
                .Where(e => e.Key.Item2 == pageId && e.Key.Item3 == surface)
                .Select(e => e.Value)
                .FirstOrDefault());

        public Task AddAsync(MessengerPageConnection connection, CancellationToken cancellationToken)
        {
            Added.Add(connection);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
