// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Feeds;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #8318 layer 3 (board Integrations) — the iCal link of the space as rows of the block «Календар»: off, a pill «Enable»; on, a pill «Copy» and the links «Refresh the link» (two presses) and «Turn off».
public sealed class IcalFeedRowsTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());

    private IRenderedComponent<IcalFeedRows> RenderWith(FakeFeedClient client)
    {
        Services.RemoveAll<IPublicCalendarFeedClient>();
        Services.AddSingleton<IPublicCalendarFeedClient>(client);
        return Render<IcalFeedRows>(p => p.Add(c => c.Tenant, Tenant));
    }

    [Fact]
    public void Off_ShowsTheRowWithAnEnablePill_AndNoLinks()
    {
        var cut = RenderWith(new FakeFeedClient(false));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[name=ical-enable]")));
        Assert.Contains("for any calendar", cut.Find("[name=ical-row]").TextContent);
        Assert.Empty(cut.FindAll(".icr-links"));
    }

    [Fact]
    public async Task Enable_TurnsTheLinkOn_AndTheRowOffersCopyAndTheTwoLinks()
    {
        var client = new FakeFeedClient(false);
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => cut.Find("[name=ical-enable]"));

        await cut.InvokeAsync(() => cut.Find("[name=ical-enable]").Click());

        cut.WaitForAssertion(() =>
        {
            Assert.True(client.EnableCalled);
            Assert.NotNull(cut.Find("[name=ical-copy]"));
            Assert.NotNull(cut.Find("[name=ical-regenerate]"));
            Assert.NotNull(cut.Find("[name=ical-disable]"));
        });
    }

    [Fact]
    public async Task Refresh_WarnsOnTheFirstPress_AndRegeneratesOnTheSecond()
    {
        var client = new FakeFeedClient(true);
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => cut.Find("[name=ical-regenerate]"));

        await cut.InvokeAsync(() => cut.Find("[name=ical-regenerate]").Click());

        Assert.False(client.RegenerateCalled);
        Assert.NotEmpty(cut.FindAll(".icr-warn"));

        await cut.InvokeAsync(() => cut.Find("[name=ical-regenerate]").Click());

        cut.WaitForAssertion(() => Assert.True(client.RegenerateCalled));
    }

    [Fact]
    public async Task TurnOff_DisablesTheLink_AndTheRowGoesBackToAnEnablePill()
    {
        var client = new FakeFeedClient(true);
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => cut.Find("[name=ical-disable]"));

        await cut.InvokeAsync(() => cut.Find("[name=ical-disable]").Click());

        cut.WaitForAssertion(() =>
        {
            Assert.True(client.DisableCalled);
            Assert.NotNull(cut.Find("[name=ical-enable]"));
            Assert.Empty(cut.FindAll(".icr-links"));
        });
    }

    private sealed class FakeFeedClient(bool active) : IPublicCalendarFeedClient
    {
        private bool _active = active;

        public bool EnableCalled { get; private set; }
        public bool RegenerateCalled { get; private set; }
        public bool DisableCalled { get; private set; }

        public Task<PublicCalendarFeedStatus> GetStudioStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult(new PublicCalendarFeedStatus(_active, _active ? "https://x/feed.ics" : null, null, null));

        public Task<PublicCalendarFeedResult> EnableStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            EnableCalled = true;
            _active = true;
            return Task.FromResult(new PublicCalendarFeedResult(true, null));
        }

        public Task<PublicCalendarFeedResult> RegenerateStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            RegenerateCalled = true;
            return Task.FromResult(new PublicCalendarFeedResult(true, null));
        }

        public Task<PublicCalendarFeedResult> DisableStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            DisableCalled = true;
            _active = false;
            return Task.FromResult(new PublicCalendarFeedResult(true, null));
        }

        public Task<PublicCalendarFeedStatus> GetPractitionerStatusAsync(PlatformActorId actorId, string webhookBaseUrl, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PublicCalendarFeedResult> EnablePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PublicCalendarFeedResult> RegeneratePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PublicCalendarFeedResult> DisablePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
