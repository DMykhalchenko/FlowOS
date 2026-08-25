using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Feeds;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4406 — PublicCalendarFeedSettingsBody rides the flat/line canon (component-canon §1.3/§2/§4a):
// tonal-hairline section + key/value status line-rows, no boxed .flow-panel form cards (the twin of
// TelegramSettingsBody). Not-connected renders an AssistRow (text action, no Switch); connected
// renders status rows + a two-press Regenerate + destructive Disable.
public sealed class PublicCalendarFeedSettingsBodyTests : FlowOSTestContext
{
    private static readonly Guid ActorId = Guid.NewGuid();

    [Fact]
    public void NotConnected_RendersAssistRow_WithEnableAction_NoPanelCards()
    {
        var cut = RenderWith(new FakePublicCalendarFeedClient());

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll("section.pcf-grp"));
            Assert.Empty(cut.FindAll(".flow-panel"));
            Assert.Single(cut.FindAll("section.pcf-grp .asr"));
            Assert.Contains(cut.FindAll("button"), b => b.ClassList.Contains("pcf-row-action"));
        });
    }

    [Fact]
    public async Task Enable_Click_ShowsSubscribeUrlAndConnectedState()
    {
        var client = new FakePublicCalendarFeedClient();
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.pcf-row-action")));
        await cut.InvokeAsync(() => cut.Find("button.pcf-row-action").Click());

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".pcf-rows .pcf-row"));
            Assert.Contains("/feeds/ical/", cut.Markup, StringComparison.Ordinal);
            Assert.Empty(cut.FindAll("section.pcf-grp .asr"));
        });
        Assert.True(client.EnableCalled);
    }

    [Fact]
    public async Task Regenerate_FirstClick_ShowsWarning_SecondClick_Confirms()
    {
        var client = new FakePublicCalendarFeedClient(initiallyActive: true);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pcf-rows .pcf-row")));

        var regenerateButton = () => cut.FindAll("button.pcf-row-action").First(b => !b.ClassList.Contains("destructive"));
        await cut.InvokeAsync(() => regenerateButton().Click());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pcf-warn")));
        Assert.False(client.RegenerateCalled); // first press only warns — does not call the client yet

        await cut.InvokeAsync(() => regenerateButton().Click());

        cut.WaitForAssertion(() => Assert.True(client.RegenerateCalled));
    }

    [Fact]
    public async Task Disable_Click_ReturnsToNotConnectedState()
    {
        var client = new FakePublicCalendarFeedClient(initiallyActive: true);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pcf-rows .pcf-row")));
        var disableButton = cut.Find("button.pcf-row-action.destructive");
        await cut.InvokeAsync(() => disableButton.Click());

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll("section.pcf-grp .asr"));
            Assert.Empty(cut.FindAll(".pcf-rows .pcf-row"));
        });
        Assert.True(client.DisableCalled);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWith(
        FakePublicCalendarFeedClient client, TenantId? tenant = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim("platform_actor_id", ActorId.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        Services.AddSingleton<IPublicCalendarFeedClient>(client);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PublicCalendarFeedSettingsBody>(child =>
            {
                if (tenant is { } t)
                    child.Add(p => p.Tenant, t);
            }));
    }

    // A single in-memory scope stands in for both Practitioner/Integrations Application handlers —
    // the component itself decides Studio vs Practitioner only by which Tenant param it was given,
    // so one fake exercises both call paths identically.
    private sealed class FakePublicCalendarFeedClient(bool initiallyActive = false) : IPublicCalendarFeedClient
    {
        private bool _active = initiallyActive;
        private int _generation;

        public bool EnableCalled { get; private set; }
        public bool RegenerateCalled { get; private set; }
        public bool DisableCalled { get; private set; }

        private PublicCalendarFeedStatus Status(string baseUrl) => _active
            ? new PublicCalendarFeedStatus(true, $"{baseUrl.TrimEnd('/')}/feeds/ical/tok-{_generation}.ics", DateTimeOffset.UtcNow, null)
            : new PublicCalendarFeedStatus(false, null, null, null);

        public Task<PublicCalendarFeedStatus> GetPractitionerStatusAsync(PlatformActorId actorId, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult(Status(webhookBaseUrl));

        public Task<PublicCalendarFeedResult> EnablePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        {
            EnableCalled = true;
            _active = true;
            _generation++;
            return Task.FromResult(new PublicCalendarFeedResult(true, null));
        }

        public Task<PublicCalendarFeedResult> RegeneratePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        {
            RegenerateCalled = true;
            _generation++;
            return Task.FromResult(new PublicCalendarFeedResult(true, null));
        }

        public Task<PublicCalendarFeedResult> DisablePractitionerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        {
            DisableCalled = true;
            _active = false;
            return Task.FromResult(new PublicCalendarFeedResult(true, null));
        }

        public Task<PublicCalendarFeedStatus> GetStudioStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult(Status(webhookBaseUrl));

        public Task<PublicCalendarFeedResult> EnableStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            EnableCalled = true;
            _active = true;
            _generation++;
            return Task.FromResult(new PublicCalendarFeedResult(true, null));
        }

        public Task<PublicCalendarFeedResult> RegenerateStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            RegenerateCalled = true;
            _generation++;
            return Task.FromResult(new PublicCalendarFeedResult(true, null));
        }

        public Task<PublicCalendarFeedResult> DisableStudioAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            DisableCalled = true;
            _active = false;
            return Task.FromResult(new PublicCalendarFeedResult(true, null));
        }
    }
}
