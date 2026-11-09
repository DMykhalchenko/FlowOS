using System.Security.Claims;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Infrastructure;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Localization;
using FlowOS.Web.Messenger;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// #3709 — MessengerSettingsBody rides the flat/line canon (component-canon §1.3/§2/§4a), the twin of
// TelegramSettingsBody/IntegrationsSettingsBody: tonal-hairline sections + key/value status line-rows,
// no boxed .flow-panel form cards. One group per surface, always both — AC2's honesty rule (absence is
// stated, never silent).
public sealed class MessengerSettingsBodyTests : FlowOSTestContext
{
    [Fact]
    public void BothSurfacesNotConnected_RendersBothGroups_WithConnectLinks_NoPanelCards()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(
        [
            new MessengerPageStatusDto(MessengerSurface.Facebook, "NotConnected", null),
            new MessengerPageStatusDto(MessengerSurface.Instagram, "NotConnected", null),
        ]));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll("section.msb-grp").Count);
            Assert.Empty(cut.FindAll(".flow-panel"));
            Assert.Empty(cut.FindAll("button.msb-action"));

            var links = cut.FindAll("a.msb-action");
            Assert.Contains(links, a => a.GetAttribute("href") == "/connect/messenger-page/facebook/start");
            Assert.Contains(links, a => a.GetAttribute("href") == "/connect/messenger-page/instagram/start");
        });
    }

    [Fact]
    public void ConnectedSurface_ShowsStateRow_AndDisconnectAction_NoConnectLinkForIt()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(
        [
            new MessengerPageStatusDto(MessengerSurface.Facebook, "Connected", null),
            new MessengerPageStatusDto(MessengerSurface.Instagram, "NotConnected", null),
        ]));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".msb-rows .msb-row"));
            Assert.Single(cut.FindAll("a.msb-action"));   // only the still-unconnected surface offers Connect
            Assert.Contains(cut.FindAll("button"), b => b.TextContent.Contains("Disconnect", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void DegradedSurface_ShowsTheStoredReason()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(
        [
            new MessengerPageStatusDto(MessengerSurface.Facebook, "Degraded", "token revoked by provider"),
            new MessengerPageStatusDto(MessengerSurface.Instagram, "NotConnected", null),
        ]));

        cut.WaitForAssertion(() => Assert.Contains("token revoked by provider", cut.Markup));
    }

    [Fact]
    public void ClickingDisconnect_CallsTheClientForThatSurface()
    {
        var client = new FakeMessengerAdminClient(
        [
            new MessengerPageStatusDto(MessengerSurface.Facebook, "Connected", null),
            new MessengerPageStatusDto(MessengerSurface.Instagram, "NotConnected", null),
        ]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button")));
        var disconnectButton = cut.FindAll("button")
            .First(b => b.TextContent.Contains("Disconnect", StringComparison.OrdinalIgnoreCase));
        disconnectButton.Click();

        cut.WaitForAssertion(() => Assert.Equal(MessengerSurface.Facebook, client.LastDisconnectedSurface));
    }

    /// <summary>
    /// #3970 — the deployment has no Meta App (<c>Meta:AppId</c> blank, as staging had). The Connect link
    /// must be gone from BOTH surfaces: following it built a dialog URL carrying <c>client_id=</c> and
    /// Facebook refused with «Недійсний ідентифікатор додатка» on its own domain.
    /// </summary>
    [Fact]
    public void MetaAppNotConfigured_WithdrawsBothConnectLinks_AndSaysWhy()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(
        [
            new MessengerPageStatusDto(MessengerSurface.Facebook, "NotConnected", null),
            new MessengerPageStatusDto(MessengerSurface.Instagram, "NotConnected", null),
        ]), metaAppId: string.Empty);

        cut.WaitForAssertion(() =>
        {
            // Both surfaces still state their own status — what is withdrawn is the affordance, not the row.
            Assert.Equal(2, cut.FindAll("section.msb-grp").Count);
            Assert.Empty(cut.FindAll("a.msb-action"));
            Assert.NotEmpty(cut.FindAll(".flow-inline-message-error"));
        });
    }

    /// <summary>
    /// The control, and it is not optional: a guard that withdrew the link UNCONDITIONALLY — an inverted
    /// <c>!</c>, or an options binding that resolves empty in every environment — passes the test above and
    /// leaves the suite green while no studio anywhere can connect a Page. The only difference between the
    /// two cases must be the configured App ID.
    /// </summary>
    [Fact]
    public void MetaAppConfigured_StillOffersTheConnectLink_AndNoWarning()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(
        [
            new MessengerPageStatusDto(MessengerSurface.Facebook, "NotConnected", null),
            new MessengerPageStatusDto(MessengerSurface.Instagram, "NotConnected", null),
        ]), metaAppId: "test-meta-app-id");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll("a.msb-action").Count);
            Assert.Empty(cut.FindAll(".flow-inline-message-error"));
        });
    }

    /// <summary>
    /// An App ID with no App Secret is treated as unconfigured. Offering the link here would open the
    /// consent dialog, take the admin's grant, and only then fail the code-for-token exchange — which the
    /// admin can only read as «could not connect», on a retry that can never succeed. The two values come
    /// from different places, so half-configured is the likely state, not a contrived one.
    /// </summary>
    [Fact]
    public void MetaAppIdWithoutSecret_IsTreatedAsUnconfigured()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(
        [
            new MessengerPageStatusDto(MessengerSurface.Facebook, "NotConnected", null),
            new MessengerPageStatusDto(MessengerSurface.Instagram, "NotConnected", null),
        ]), metaAppId: "test-meta-app-id", metaAppSecret: string.Empty);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("a.msb-action"));
            Assert.NotEmpty(cut.FindAll(".flow-inline-message-error"));
        });
    }

    /// <summary>
    /// A connected surface keeps its Disconnect action even on an unconfigured deployment — the credential
    /// gap blocks NEW consent, and a studio that connected while the app was configured must still be able
    /// to sever the link (the same reason a Degraded connection keeps its Disconnect, per the page spec).
    /// </summary>
    [Fact]
    public void MetaAppNotConfigured_StillOffersDisconnectForAConnectedSurface()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(
        [
            new MessengerPageStatusDto(MessengerSurface.Facebook, "Connected", null),
            new MessengerPageStatusDto(MessengerSurface.Instagram, "NotConnected", null),
        ]), metaAppId: string.Empty);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("a.msb-action"));
            Assert.Contains(cut.FindAll("button"), b => b.TextContent.Contains("Disconnect", StringComparison.OrdinalIgnoreCase));
        });
    }

    /// <summary>
    /// #5626 — before this fix, every callback failure rendered the same generic sentence regardless of
    /// cause. A studio admin whose Meta App is misconfigured (App Domains, e.g.) and one who merely closed
    /// the consent dialog both saw "Could not connect the page. Please try again." — indistinguishable, and
    /// only one of the two can ever be fixed by trying again.
    /// </summary>
    [Theory]
    [InlineData("declined", "MessengerSettings.ConnectFailedDeclined")]
    [InlineData("session", "MessengerSettings.ConnectFailedSession")]
    [InlineData("refused", "MessengerSettings.ConnectFailedRefused")]
    public void ConnectError_WithReason_ShowsTheReasonSpecificMessage(string reason, string expectedResourceKey)
    {
        var cut = RenderWith(new FakeMessengerAdminClient(
        [
            new MessengerPageStatusDto(MessengerSurface.Facebook, "NotConnected", null),
            new MessengerPageStatusDto(MessengerSurface.Instagram, "NotConnected", null),
        ]), navigateBeforeRender: nav => nav.NavigateTo(nav.GetUriWithQueryParameters(
            new Dictionary<string, object?> { ["messenger"] = "error", ["reason"] = reason })));

        cut.WaitForAssertion(() =>
        {
            var localized = ResolveAdminResourceString(cut, expectedResourceKey);
            Assert.Contains(localized, cut.Markup);
        });
    }

    /// <summary>
    /// The control: an absent or unrecognized reason (an older bookmarked callback URL, or a failure that
    /// never reaches this component — Meta's own dialog error page for a domain outside App Domains never
    /// redirects back here at all) falls back to the pre-#5626 generic message rather than showing nothing
    /// or throwing.
    /// </summary>
    [Fact]
    public void ConnectError_WithNoReason_FallsBackToTheGenericMessage()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(
        [
            new MessengerPageStatusDto(MessengerSurface.Facebook, "NotConnected", null),
            new MessengerPageStatusDto(MessengerSurface.Instagram, "NotConnected", null),
        ]), navigateBeforeRender: nav => nav.NavigateTo(nav.GetUriWithQueryParameter("messenger", "error")));

        cut.WaitForAssertion(() =>
        {
            var localized = ResolveAdminResourceString(cut, "MessengerSettings.ConnectFailed");
            Assert.Contains(localized, cut.Markup);
        });
    }

    private static string ResolveAdminResourceString(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string key)
    {
        var localizer = cut.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<AdminResource>>();
        return localizer[key];
    }

    [Fact]
    public async Task TheBodyIsOneRow_AndTheSurfacesAreInItsSheet_ClosedWithTheDoneKey()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(
        [
            new MessengerPageStatusDto(MessengerSurface.Facebook, "NotConnected", null),
            new MessengerPageStatusDto(MessengerSurface.Instagram, "NotConnected", null),
        ]));

        // RenderWith opened the sheet: both surfaces are in it, and the page itself carries one row.
        Assert.Equal(2, cut.FindAll(".msb-sheet section.msb-grp").Count);
        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();
        Assert.Equal("Done", Assert.Single(dock.Current!.Keys!).Label);

        await cut.InvokeAsync(() => dock.Current!.Keys![0].OnClick.InvokeAsync());

        Assert.Empty(cut.FindAll(".msb-sheet"));
        Assert.Single(cut.FindAll("[name=messenger-row]"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWith(
        FakeMessengerAdminClient client,
        string metaAppId = "test-meta-app-id",
        string metaAppSecret = "test-meta-app-secret",
        Action<NavigationManager>? navigateBeforeRender = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        Services.AddSingleton<IMessengerAdminClient>(client);
        Services.AddSingleton<IOptions<MetaAppOptions>>(
            Options.Create(new MetaAppOptions { AppId = metaAppId, AppSecret = metaAppSecret }));

        // Navigating (which resolves NavigationManager from Services) must happen AFTER the AddSingleton
        // calls above and BEFORE Render — bUnit locks the service collection against further registration
        // the moment any service is first resolved.
        navigateBeforeRender?.Invoke(Services.GetRequiredService<NavigationManager>());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MessengerSettingsBody>());

        // Board Integrations (#8318, layer 4): the body is ONE row «Messenger ›» and the two surfaces live in its sheet — open it (a connect round-trip opens it by itself).
        cut.WaitForAssertion(() => Assert.True(cut.FindAll("[name=messenger-row]").Count == 1 || cut.FindAll("section.flow-state-panel").Count == 1));
        if (cut.FindAll(".msb-sheet").Count == 0 && cut.FindAll("[name=messenger-row]").Count == 1)
            cut.Find("[name=messenger-row]").Click();
        return cut;
    }

    private sealed class FakeMessengerAdminClient(IReadOnlyList<MessengerPageStatusDto> statuses) : IMessengerAdminClient
    {
        public MessengerSurface? LastDisconnectedSurface { get; private set; }

        public Task<IReadOnlyList<MessengerPageStatusDto>> GetStatusAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(statuses);

        public Task<bool> DisconnectAsync(Guid tenantId, MessengerSurface surface, CancellationToken cancellationToken)
        {
            LastDisconnectedSurface = surface;
            return Task.FromResult(true);
        }
    }
}
