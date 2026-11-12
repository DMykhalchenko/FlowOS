using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Application;

// Meta v2 L2 (#10243) — the space's «Facebook та Instagram» connect through Facebook Login for Business.
public sealed class CompleteMetaBusinessConnectHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 20, 0, 0, TimeSpan.Zero);
    private const string RedirectUri = "https://flowos.example/connect/meta/callback";

    [Fact]
    public async Task HandleAsync_PageWithInstagram_ConnectsBothSurfacesWithOneEncryptedPageToken()
    {
        var oauth = new FakeMetaOAuthClient
        {
            Pages = [new MetaPageResult("page-1", "Простір Дихання", "plain-page-token")],
            InstagramUsername = "prostir_dykhannia",
        };
        var pages = new FakeMessengerPageConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();

        await Build(oauth, pages, encryption).HandleAsync(new(Tenant, "code", RedirectUri), CancellationToken.None);

        Assert.Equal(2, pages.Added.Count);
        var facebook = Assert.Single(pages.Added, c => c.Surface == MessengerSurface.Facebook);
        var instagram = Assert.Single(pages.Added, c => c.Surface == MessengerSurface.Instagram);
        Assert.Equal(new MetaPageId("page-1"), facebook.PageId);
        Assert.Equal(new MetaPageId("page-1"), instagram.PageId);
        Assert.Equal("Простір Дихання", facebook.PageName);
        Assert.Null(facebook.Username);
        Assert.Equal("prostir_dykhannia", instagram.Username);
        Assert.Equal("plain-page-token", encryption.Decrypt(facebook.PageAccessToken, Tenant));
        Assert.NotEqual("plain-page-token", facebook.PageAccessToken);
        Assert.Equal("code", oauth.ExchangedCode);
        Assert.Equal(RedirectUri, oauth.ExchangedRedirectUri);
    }

    [Fact]
    public async Task HandleAsync_PageWithoutInstagram_ConnectsOnlyFacebook()
    {
        var oauth = new FakeMetaOAuthClient { Pages = [new MetaPageResult("page-1", "Простір Дихання", "t")] };
        var pages = new FakeMessengerPageConnectionRepository();

        await Build(oauth, pages).HandleAsync(new(Tenant, "code", RedirectUri), CancellationToken.None);

        var only = Assert.Single(pages.Added);
        Assert.Equal(MessengerSurface.Facebook, only.Surface);
    }

    [Theory]
    [InlineData(MetaTokenGrant.BusinessSystemUser, MetaTokenGrant.BusinessSystemUser)]
    [InlineData(MetaTokenGrant.User, MetaTokenGrant.User)]
    [InlineData(null, MetaTokenGrant.User)]
    public async Task HandleAsync_RecordsWhoseAuthorityTheTokenCarries_AndAnUnreadableKindAsTheWeakerUserGrant(
        MetaTokenGrant? readKind, MetaTokenGrant stored)
    {
        var oauth = new FakeMetaOAuthClient
        {
            Pages = [new MetaPageResult("page-1", "P", "t")],
            InstagramUsername = "p_ig",
            TokenGrant = readKind,
        };
        var pages = new FakeMessengerPageConnectionRepository();

        await Build(oauth, pages).HandleAsync(new(Tenant, "code", RedirectUri), CancellationToken.None);

        Assert.All(pages.Added, c => Assert.Equal(stored, c.TokenGrant));
    }

    [Theory]
    [InlineData(null, "messenger.no_pages_available")]
    [InlineData("public_profile", "messenger.no_pages.permission_not_granted")]
    [InlineData("pages_show_list", "messenger.no_pages.no_direct_role")]
    public async Task HandleAsync_NoPages_RefusesWithTheCauseAndConnectsNothing(string? granted, string expectedKey)
    {
        var oauth = new FakeMetaOAuthClient { Pages = [], GrantedPermissions = granted is null ? null : [granted] };
        var pages = new FakeMessengerPageConnectionRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Build(oauth, pages).HandleAsync(new(Tenant, "code", RedirectUri), CancellationToken.None));

        Assert.Equal(expectedKey, ex.Message);
        Assert.Empty(pages.Added);
    }

    [Fact]
    public async Task HandleAsync_AnotherPageChosen_RetiresThePreviousPageOnBothSurfaces()
    {
        var pages = new FakeMessengerPageConnectionRepository();
        var oldFacebook = MessengerPageConnection.Connect(Tenant, new MetaPageId("old"), MessengerSurface.Facebook, "enc", Now.AddDays(-9));
        var oldInstagram = MessengerPageConnection.Connect(Tenant, new MetaPageId("old"), MessengerSurface.Instagram, "enc", Now.AddDays(-9), "old_ig");
        pages.Existing[(Tenant, new MetaPageId("old"), MessengerSurface.Facebook)] = oldFacebook;
        pages.Existing[(Tenant, new MetaPageId("old"), MessengerSurface.Instagram)] = oldInstagram;
        var oauth = new FakeMetaOAuthClient
        {
            Pages = [new MetaPageResult("new", "Нова сторінка", "t")],
            InstagramUsername = "new_ig",
        };

        await Build(oauth, pages).HandleAsync(new(Tenant, "code", RedirectUri), CancellationToken.None);

        Assert.Equal(MessengerPageConnectionStatus.Disconnected, oldFacebook.Status);
        Assert.Equal(MessengerPageConnectionStatus.Disconnected, oldInstagram.Status);
        Assert.All(pages.Added, c => Assert.Equal(new MetaPageId("new"), c.PageId));
    }

    [Fact]
    public async Task HandleAsync_ChosenPageHasNoInstagram_RetiresTheInstagramOfThePreviousPage()
    {
        var pages = new FakeMessengerPageConnectionRepository();
        var oldInstagram = MessengerPageConnection.Connect(Tenant, new MetaPageId("old"), MessengerSurface.Instagram, "enc", Now.AddDays(-9), "old_ig");
        pages.Existing[(Tenant, new MetaPageId("old"), MessengerSurface.Instagram)] = oldInstagram;
        var oauth = new FakeMetaOAuthClient { Pages = [new MetaPageResult("new", "Нова сторінка", "t")] };

        await Build(oauth, pages).HandleAsync(new(Tenant, "code", RedirectUri), CancellationToken.None);

        Assert.Equal(MessengerPageConnectionStatus.Disconnected, oldInstagram.Status);
        Assert.Equal(Now, oldInstagram.DisconnectedAtUtc);
    }

    // The control for the test above: the same Page, reconnected without its Instagram having changed, keeps a live Instagram connection —
    // the retire rule must hit only a connection of ANOTHER Page.
    [Fact]
    public async Task HandleAsync_SamePageReconnected_KeepsItsConnectionsLive()
    {
        var pages = new FakeMessengerPageConnectionRepository();
        var facebook = MessengerPageConnection.Connect(Tenant, new MetaPageId("page-1"), MessengerSurface.Facebook, "enc", Now.AddDays(-9));
        var instagram = MessengerPageConnection.Connect(Tenant, new MetaPageId("page-1"), MessengerSurface.Instagram, "enc", Now.AddDays(-9), "ig");
        pages.Existing[(Tenant, new MetaPageId("page-1"), MessengerSurface.Facebook)] = facebook;
        pages.Existing[(Tenant, new MetaPageId("page-1"), MessengerSurface.Instagram)] = instagram;
        var oauth = new FakeMetaOAuthClient { Pages = [new MetaPageResult("page-1", "P", "t")], InstagramUsername = "ig" };

        await Build(oauth, pages).HandleAsync(new(Tenant, "code", RedirectUri), CancellationToken.None);

        Assert.Empty(pages.Added);
        Assert.Equal(MessengerPageConnectionStatus.Connected, facebook.Status);
        Assert.Equal(MessengerPageConnectionStatus.Connected, instagram.Status);
    }

    // Review of #10243: data from the per-surface connect can hold TWO live Pages for one surface. Reconnecting one of them must retire the
    // other — reading only the first live connection would find the Page being reconnected and leave the other one live.
    [Fact]
    public async Task HandleAsync_TwoLivePagesFromTheOldConnect_ReconnectingOneRetiresTheOther()
    {
        var pages = new FakeMessengerPageConnectionRepository();
        var chosen = MessengerPageConnection.Connect(Tenant, new MetaPageId("chosen"), MessengerSurface.Facebook, "enc", Now.AddDays(-9));
        var other = MessengerPageConnection.Connect(Tenant, new MetaPageId("other"), MessengerSurface.Facebook, "enc", Now.AddDays(-8));
        pages.Existing[(Tenant, new MetaPageId("chosen"), MessengerSurface.Facebook)] = chosen;
        pages.Existing[(Tenant, new MetaPageId("other"), MessengerSurface.Facebook)] = other;
        var oauth = new FakeMetaOAuthClient { Pages = [new MetaPageResult("chosen", "P", "t")] };

        await Build(oauth, pages).HandleAsync(new(Tenant, "code", RedirectUri), CancellationToken.None);

        Assert.Equal(MessengerPageConnectionStatus.Connected, chosen.Status);
        Assert.Equal(MessengerPageConnectionStatus.Disconnected, other.Status);
        Assert.Equal(Now, other.DisconnectedAtUtc);
    }

    private static CompleteMetaBusinessConnectHandler Build(
        IMetaOAuthClient oauth, FakeMessengerPageConnectionRepository pages, FakeCredentialEncryptionService? encryption = null)
        => new(oauth, encryption ?? new FakeCredentialEncryptionService(), new ConnectMessengerPageHandler(pages, new FixedClock(Now)), pages, new FixedClock(Now));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
