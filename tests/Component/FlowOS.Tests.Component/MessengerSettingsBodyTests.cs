using System.Security.Claims;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Messenger;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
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

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWith(FakeMessengerAdminClient client)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        Services.AddSingleton<IMessengerAdminClient>(client);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MessengerSettingsBody>());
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
