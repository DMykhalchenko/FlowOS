// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Zoom;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Web.Billing;
using FlowOS.Web.Feeds;
using FlowOS.Web.Integrations;
using FlowOS.Web.Messenger;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FlowOS.Tests.Component;

// #13632 — the states on the second line of the «Викладання» settings cards.
public sealed class TeacherSettingsFactsClientTests
{
    private readonly PlatformActorId _teacher = new(Guid.NewGuid());
    private readonly IPractitionerGoogleCalendarClient _calendar = Substitute.For<IPractitionerGoogleCalendarClient>();
    private readonly IPractitionerInstagramClient _instagram = Substitute.For<IPractitionerInstagramClient>();
    private readonly IPublicCalendarFeedClient _feed = Substitute.For<IPublicCalendarFeedClient>();
    private readonly ISubscriptionBillingClient _billing = Substitute.For<ISubscriptionBillingClient>();

    private readonly IPractitionerClient _profiles = Substitute.For<IPractitionerClient>();

    private TeacherSettingsFactsClient Client(IZoomClient? zoom = null, IAdsConversionsClient? ads = null) =>
        new(_calendar, _instagram, zoom ?? new FakeZoomClient(), ads ?? new FakeAdsConversionsClient(), _feed, _billing, _profiles, NullLogger<TeacherSettingsFactsClient>.Instance);

    [Fact]
    public async Task ReadsEachConnection_AsConnectedOrNot()
    {
        _calendar.GetStatusAsync(_teacher, default).ReturnsForAnyArgs(new PractitionerGoogleCalendarStatus(PractitionerIntegrationStatus.Connected, null, null));
        _feed.GetPractitionerStatusAsync(_teacher, "https://x/", default).ReturnsForAnyArgs(new PublicCalendarFeedStatus(true, null, null, null));

        var facts = await Client(new FakeZoomClient(enabled: true, new ZoomConnectionState(ZoomConnectionStatus.Revoked, null)))
            .GetAsync(_teacher, isIndependent: true, "https://x/", CancellationToken.None);

        Assert.True(facts.CalendarConnected);
        Assert.False(facts.InstagramConnected);
        Assert.False(facts.ZoomConnected);
        Assert.True(facts.FeedOn);
    }

    [Fact]
    public async Task ATeacherOfAStudio_HasNoFeedAndNoTariffRead_AndAZoomFlagOffReadsNothing()
    {
        var facts = await Client().GetAsync(_teacher, isIndependent: false, "https://x/", CancellationToken.None);

        Assert.Null(facts.FeedOn);
        Assert.Null(facts.Tariff);
        Assert.Null(facts.ZoomConnected);
        await _feed.DidNotReceiveWithAnyArgs().GetPractitionerStatusAsync(default, default!, default);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, null)]
    public async Task TheAdConversionsState_IsRead_OnlyWithTheFlagOn(bool enabled, bool? expected)
    {
        var ads = new FakeAdsConversionsClient(enabled, new FlowOS.Modules.Integrations.Application.AdsConversions.AdsConversionsView(true, "1", DateTimeOffset.UnixEpoch));

        Assert.Equal(expected, (await Client(ads: ads).GetAsync(_teacher, isIndependent: false, "https://x/", CancellationToken.None)).AdsConversionsConnected);
    }

    [Fact]
    public async Task AReadThatFails_CostsOnlyItsOwnState()
    {
        _calendar.GetStatusAsync(_teacher, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("boom"));
        _feed.GetPractitionerStatusAsync(_teacher, "https://x/", default).ReturnsForAnyArgs(new PublicCalendarFeedStatus(false, null, null, null));

        var facts = await Client().GetAsync(_teacher, isIndependent: true, "https://x/", CancellationToken.None);

        Assert.Null(facts.CalendarConnected);
        Assert.False(facts.FeedOn);
    }
}
