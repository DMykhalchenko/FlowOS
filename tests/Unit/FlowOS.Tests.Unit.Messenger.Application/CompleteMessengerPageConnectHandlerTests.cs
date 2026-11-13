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
}
