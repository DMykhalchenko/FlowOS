// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.Zoom;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Integrations;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// Zoom Z1 (#10373) — «Викладання» → «Zoom»: boards TeachZoom (not connected), TeachZoomOn (paid account), TeachZoomOnBasic (free account), TeachZoomReconnect (Zoom no longer accepts the access).
public sealed class TeachZoomSheetTests : FlowOSTestContext
{
    private static readonly Guid Actor = Guid.NewGuid();

    private string Text(string key) => Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<AdminResource>>()[key];

    private IRenderedComponent<TeachZoomSheet> RenderSheet(FakeZoomClient zoom, string? outcome = null, string? reason = null)
    {
        Services.AddSingleton<IZoomClient>(zoom);
        return Render<TeachZoomSheet>(p => p.Add(x => x.ActorId, Actor).Add(x => x.Outcome, outcome).Add(x => x.Reason, reason));
    }

    private static FakeZoomClient Connected(ZoomPlan plan) => new(enabled: true, new ZoomConnectionState(ZoomConnectionStatus.Connected, plan));

    [Fact]
    public void NotConnected_OffersTheConnectDoor_AtThePathTheOwnerRegistered()
    {
        var cut = RenderSheet(new FakeZoomClient(enabled: true));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("/connect/practitioner-zoom/start", cut.Find("a[name=zoom-connect]").GetAttribute("href"));
            Assert.Contains(Text("TeachZoom.Intro"), cut.Markup);
            Assert.Empty(cut.FindAll("[name=zoom-disconnect]"));
        });
    }

    [Theory]
    [InlineData(ZoomPlan.Licensed, "TeachZoom.PlanLicensed", "TeachZoom.LicensedText")]
    [InlineData(ZoomPlan.Basic, "TeachZoom.PlanBasic", "TeachZoom.BasicText")]
    public void Connected_SaysThePlanInWords_AndTheWhatItMeans_AndOffersOneDisconnect(ZoomPlan plan, string planKey, string textKey)
    {
        var cut = RenderSheet(Connected(plan));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(Text(planKey), cut.Find("[name=zoom-plan]").TextContent.Trim());
            Assert.Contains(Text(textKey), cut.Markup);
            Assert.Contains(Text("TeachZoom.DisconnectNote"), cut.Markup);
            Assert.Single(cut.FindAll("[name=zoom-disconnect]"));
            Assert.Empty(cut.FindAll("a[name=zoom-connect]"));
        });
    }

    [Fact]
    public void Revoked_SaysZoomNoLongerAcceptsTheAccess_AndOffersToConnectAgain()
    {
        var cut = RenderSheet(new FakeZoomClient(enabled: true, new ZoomConnectionState(ZoomConnectionStatus.Revoked, null)));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(Text("TeachZoom.ReconnectState"), cut.Find("[name=zoom-reconnect-state]").TextContent.Trim());
            Assert.Contains(Text("TeachZoom.ReconnectText"), cut.Markup);
            Assert.Equal("/connect/practitioner-zoom/start", cut.Find("a[name=zoom-connect]").GetAttribute("href"));
            Assert.Equal(Text("TeachZoom.Reconnect"), cut.Find("a[name=zoom-connect]").TextContent.Trim());
        });
    }

    [Fact]
    public void Disconnect_GoesThroughTheClient_AndTheSheetFallsBackToConnect()
    {
        var zoom = Connected(ZoomPlan.Licensed);
        var cut = RenderSheet(zoom);

        cut.WaitForAssertion(() => cut.Find("[name=zoom-disconnect]").Click());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, zoom.Disconnects);
            Assert.NotEmpty(cut.FindAll("a[name=zoom-connect]"));
            Assert.Empty(cut.FindAll("[name=zoom-disconnect]"));
        });
    }

    [Theory]
    [InlineData("unconfigured", null, "TeachZoom.Unconfigured")]
    [InlineData("error", "declined", "TeachZoom.Declined")]
    [InlineData("error", "session", "TeachZoom.Session")]
    [InlineData("error", "refused", "TeachZoom.Refused")]
    [InlineData("error", null, "TeachZoom.Refused")]
    public void AnOutcomeOfTheRoundTrip_IsOneLine(string outcome, string? reason, string key)
    {
        var cut = RenderSheet(new FakeZoomClient(enabled: true), outcome, reason);

        cut.WaitForAssertion(() => Assert.Contains(Text(key), cut.Find("p.flow-inline-message").TextContent));
    }

    [Fact]
    public void ConnectedOutcome_NeedsNoLine_TheConnectedBoardIsTheAnswer()
    {
        var cut = RenderSheet(Connected(ZoomPlan.Licensed), outcome: "connected");

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("p.flow-inline-message"));
            Assert.Single(cut.FindAll("[name=zoom-plan]"));
        });
    }
}
