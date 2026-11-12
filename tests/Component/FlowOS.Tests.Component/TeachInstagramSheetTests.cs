using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Infrastructure;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Localization;
using FlowOS.Web.Messenger;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// Meta v2 L1 (#10243) — «Викладання» → «Instagram»: boards TeachInstagram (not connected) and TeachInstagramOn (confirmed).
public sealed class TeachInstagramSheetTests : FlowOSTestContext
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly DateTimeOffset ConnectedAt = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NotConnected_OffersTheInstagramLoginDoor()
    {
        var cut = RenderSheet(new FakeInstagram(null));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("/connect/instagram/start", cut.Find("a[name=instagram-connect]").GetAttribute("href"));
            Assert.Contains(Text("TeachInstagram.Intro"), cut.Markup);
            Assert.Empty(cut.FindAll("[name=instagram-disconnect]"));
        });
    }

    [Fact]
    public void Confirmed_ShowsTheHandle_TheProfileLink_AndOneDisconnect()
    {
        var cut = RenderSheet(new FakeInstagram(new PractitionerInstagramView("olena.koval", ConnectedAt)));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("@olena.koval", cut.Find("[name=instagram-handle]").TextContent.Trim());
            Assert.Contains(Text("TeachInstagram.Confirmed"), cut.Markup);
            Assert.Contains("/p/olena-koval", cut.Find("[name=instagram-link-row]").TextContent);
            Assert.Single(cut.FindAll("[name=instagram-copy]"));
            Assert.Single(cut.FindAll("[name=instagram-disconnect]"));
            Assert.Empty(cut.FindAll("a[name=instagram-connect]"));
        });
    }

    [Fact]
    public void Disconnect_GoesThroughTheClient_AndTheSheetFallsBackToConnect()
    {
        var instagram = new FakeInstagram(new PractitionerInstagramView("olena.koval", ConnectedAt));
        var cut = RenderSheet(instagram);

        cut.WaitForAssertion(() => cut.Find("[name=instagram-disconnect]").Click());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(Actor, instagram.DisconnectedFor);
            Assert.Single(cut.FindAll("a[name=instagram-connect]"));
        });
    }

    [Theory]
    [InlineData("error", "taken", "TeachInstagram.Taken")]
    [InlineData("error", "declined", "TeachInstagram.Declined")]
    [InlineData("error", "session", "MessengerSettings.ConnectFailedSession")]
    [InlineData("error", "refused", "TeachInstagram.Refused")]
    [InlineData("unconfigured", null, "TeachInstagram.Unconfigured")]
    public void TheRoundTripsOutcome_IsOneLineAboveTheConnectBoard(string outcome, string? reason, string key)
    {
        var cut = RenderSheet(new FakeInstagram(null), outcome, reason);

        cut.WaitForAssertion(() => Assert.Contains(Text(key), cut.Markup));
    }

    // The control for the theory above: a successful round trip adds no line — the confirmed board is the answer.
    [Fact]
    public void Connected_AddsNoLine()
    {
        var cut = RenderSheet(new FakeInstagram(new PractitionerInstagramView("olena.koval", ConnectedAt)), "connected");

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll("[name=instagram-handle]"));
            Assert.Empty(cut.FindAll(".flow-inline-message"));
        });
    }

    [Fact]
    public void InstagramLoginNotConfigured_WithdrawsTheConnect()
    {
        var cut = RenderSheet(new FakeInstagram(null), configured: false);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains(Text("TeachInstagram.Intro"), cut.Markup);
            Assert.Empty(cut.FindAll("a[name=instagram-connect]"));
        });
    }

    private string Text(string key) =>
        Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<AdminResource>>()[key];

    private IRenderedComponent<TeachInstagramSheet> RenderSheet(
        FakeInstagram instagram, string? outcome = null, string? reason = null, bool configured = true)
    {
        var practitioner = Substitute.For<IPractitionerClient>();
        practitioner.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(new PractitionerProfileDto(Guid.NewGuid(), Actor, "Олена Коваль", "olena-koval", "Published", [], [], null, null, ConnectedAt));

        Services.AddSingleton<IPractitionerInstagramClient>(instagram);
        Services.AddSingleton(practitioner);
        Services.AddSingleton<IOptions<MetaAppOptions>>(Options.Create(configured
            ? new MetaAppOptions { InstagramAppId = "ig-app", InstagramAppSecret = "ig-secret" }
            : new MetaAppOptions()));

        return Render<TeachInstagramSheet>(p => p
            .Add(x => x.ActorId, Actor)
            .Add(x => x.Outcome, outcome)
            .Add(x => x.Reason, reason));
    }

    private sealed class FakeInstagram(PractitionerInstagramView? confirmed) : IPractitionerInstagramClient
    {
        private PractitionerInstagramView? _confirmed = confirmed;

        public Guid? DisconnectedFor { get; private set; }

        public Task<PractitionerInstagramView?> GetAsync(Guid actorId, CancellationToken cancellationToken) => Task.FromResult(_confirmed);

        public Task<bool> DisconnectAsync(Guid actorId, CancellationToken cancellationToken)
        {
            DisconnectedFor = actorId;
            var had = _confirmed is not null;
            _confirmed = null;
            return Task.FromResult(had);
        }
    }
}
