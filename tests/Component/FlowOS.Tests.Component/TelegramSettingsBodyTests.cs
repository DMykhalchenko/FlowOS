using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Domain.ValueObjects;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2193 (forms canon Slice A) — TelegramSettingsBody rides the flat/line canon (component-canon
// §1.3/§2/§4a): tonal-hairline sections + key/value status line-rows + a FlowLineField token field,
// no boxed .flow-panel form cards (the twin of the DONE StudioSettingsBody).
// #4529 — Announcement channels section: generate code, list/revoke channels, native <dialog> confirm.
public sealed class TelegramSettingsBodyTests : FlowOSTestContext
{
    [Fact]
    public void NotConnected_RendersFlatSections_WithLineFieldTokenAndNoPanelCards()
    {
        var cut = RenderWith(new TelegramBotStatusDto(false, null, null, "NotConfigured"));

        cut.WaitForAssertion(() =>
        {
            // Flat tonal-hairline sections, no boxed form cards.
            Assert.NotEmpty(cut.FindAll("section.tsb-grp"));
            Assert.Empty(cut.FindAll(".flow-panel"));      // no boxed panels (forbidden alert not shown)
            // Token field is a canon FlowLineField (.lf), not a boxed FlowInput.
            Assert.Single(cut.FindAll(".tsb-grp .lf input.lf-input"));
            // Not connected — no bot to add to a group, so no announcement-channels section (#4504).
            Assert.Empty(cut.FindAll("section[aria-label='Announcement channels']"));
        });
    }

    [Fact]
    public void Connected_RendersStatusLineRows_AndDisconnect_NoConnectField()
    {
        var cut = RenderWith(new TelegramBotStatusDto(true, "flow_bot", "https://x/hook", "Connected"));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".tsb-rows .tsb-row"));   // key/value status line-rows
            Assert.Empty(cut.FindAll(".flow-panel"));
            Assert.Empty(cut.FindAll("input.lf-input"));          // connected → no connect field
        });
    }

    [Fact]
    public void Connected_NoChannels_RendersEmptyState()
    {
        var cut = RenderWith(new TelegramBotStatusDto(true, "flow_bot", "https://x/hook", "Connected"), channels: []);

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll("section[aria-label='Announcement channels']"));
            Assert.Contains(cut.FindAll(".tsb-empty"), e => e.TextContent.Contains("No channels registered yet"));
        });
    }

    [Fact]
    public void Connected_WithChannels_RendersRowWithRevokeAction()
    {
        var channel = new TelegramAnnouncementChannelDto(
            Guid.NewGuid(), Guid.NewGuid(), 123L, "Синтез · клієнти", TelegramAnnouncementChannelStatus.Active,
            new PlatformActorId(Guid.NewGuid()), DateTimeOffset.UtcNow, null, null, null);

        var cut = RenderWith(new TelegramBotStatusDto(true, "flow_bot", "https://x/hook", "Connected"), channels: [channel]);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Синтез · клієнти", cut.Markup);
            Assert.Single(cut.FindAll(".tsb-row-action.destructive"));
        });
    }

    [Fact]
    public void RevokedChannels_AreFilteredOut_ShowingEmptyState()
    {
        var revoked = new TelegramAnnouncementChannelDto(
            Guid.NewGuid(), Guid.NewGuid(), 123L, "Old group", TelegramAnnouncementChannelStatus.Revoked,
            new PlatformActorId(Guid.NewGuid()), DateTimeOffset.UtcNow.AddDays(-30),
            new PlatformActorId(Guid.NewGuid()), DateTimeOffset.UtcNow, "revoked_by_studio_host");

        var cut = RenderWith(new TelegramBotStatusDto(true, "flow_bot", "https://x/hook", "Connected"), channels: [revoked]);

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("Old group", cut.Markup);
            Assert.Contains(cut.FindAll(".tsb-empty"), e => e.TextContent.Contains("No channels registered yet"));
        });
    }

    // #5574 — the Connect button used to gate on the COMMITTED (@onchange/blur) value, so it stayed
    // disabled while the person was still typing and only enabled once they clicked elsewhere — a
    // second, separate click was then needed on the now-enabled button. This proves the fix:
    // FlowLineField's OnLiveInput enables the button from the raw per-keystroke value alone. `.Input(...)`
    // fires oninput; unlike the other tests in this file it deliberately never calls `.Change(...)`, so
    // a regression back to gating on the committed value fails this test (same shape as
    // PaymentsSettingsBody's #5568 fix).
    [Fact]
    public void NotConnected_ConnectButton_EnablesFromLiveInputAlone_NoBlur()
    {
        var cut = RenderWith(new TelegramBotStatusDto(false, null, null, "NotConfigured"));

        cut.WaitForAssertion(() => Assert.True(ConnectButton(cut).HasAttribute("disabled")));

        cut.Find("input.lf-input").Input("123456:AA-bot-token");

        cut.WaitForAssertion(() => Assert.False(ConnectButton(cut).HasAttribute("disabled")));
    }

    // #5574 (review, same fix shape as #5568) — a commit must WIN over an earlier keystroke, not just
    // supply a fallback for the absence of one. Live only ever updates from oninput, so a commit that
    // arrives with no accompanying input event (a password manager dispatching only `change`) must still
    // take effect: it clears the live mirror so the resolved value falls through to the freshly committed
    // one, rather than serving the stale first-typed value forever.
    [Fact]
    public async Task Connect_UsesTheCommittedValue_WhenChangeFollowsAnEarlierInput()
    {
        var client = new FakeTelegramAdminClient(new TelegramBotStatusDto(false, null, null, "NotConfigured"), [], "TEST-CODE");
        var cut = RenderWith(client);

        var field = cut.Find("input.lf-input");
        field.Input("typed-then-overwritten");
        field.Change("autofilled-token"); // change-only commit carrying a DIFFERENT value than the last keystroke

        await cut.InvokeAsync(() => ConnectButton(cut).Click());

        cut.WaitForAssertion(() => Assert.Equal("autofilled-token", client.LastToken));
    }

    [Fact]
    public async Task Connect_Success_SubmitsTheTypedToken()
    {
        var client = new FakeTelegramAdminClient(new TelegramBotStatusDto(false, null, null, "NotConfigured"), [], "TEST-CODE");
        var cut = RenderWith(client);

        cut.Find("input.lf-input").Change("secret-token");
        await cut.InvokeAsync(() => ConnectButton(cut).Click());

        cut.WaitForAssertion(() => Assert.True(client.ConnectCalled));
        Assert.Equal("secret-token", client.LastToken);
    }

    [Fact]
    public void GenerateCode_RendersConfirmCommand_WithCopyControl()
    {
        var cut = RenderWith(new TelegramBotStatusDto(true, "flow_bot", "https://x/hook", "Connected"), channels: [], issuedCode: "7F3K-9QRT");

        var button = cut.FindAll(".tsb-actions button").Single(b => b.TextContent.Contains("Generate code"));
        button.Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("/confirm 7F3K-9QRT", cut.Markup);
            Assert.Single(cut.FindAll(".tsb-copy"));
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWith(
        TelegramBotStatusDto status,
        IReadOnlyList<TelegramAnnouncementChannelDto>? channels = null,
        string issuedCode = "TEST-CODE")
        => RenderWith(new FakeTelegramAdminClient(status, channels ?? [], issuedCode));

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWith(FakeTelegramAdminClient client)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
            new Claim("platform_actor_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        Services.AddSingleton<ITelegramAdminClient>(client);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<TelegramSettingsBody>());
    }

    // The Connect button is the page's only FlowButton with the connect icon while unconnected — named by
    // its text rather than position, matching the PaymentsSettingsBody test convention (#5368/#5568).
    private static AngleSharp.Dom.IElement ConnectButton(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
        => cut.FindAll(".tsb-actions button").Single(b => b.TextContent.Contains("Connect") && !b.TextContent.Contains("Disconnect"));

    private sealed class FakeTelegramAdminClient(
        TelegramBotStatusDto status,
        IReadOnlyList<TelegramAnnouncementChannelDto> channels,
        string issuedCode) : ITelegramAdminClient
    {
        private TelegramBotStatusDto _status = status;

        public bool ConnectCalled { get; private set; }
        public string? LastToken { get; private set; }

        public Task<TelegramBotStatusDto> GetStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult(_status);

        public Task<ConnectTelegramBotResult> ConnectAsync(TenantId tenantId, string botToken, string webhookBaseUrl, CancellationToken cancellationToken)
        {
            ConnectCalled = true;
            LastToken = botToken;
            _status = new TelegramBotStatusDto(true, "flow_bot", "https://x/hook", "Connected");
            return Task.FromResult(new ConnectTelegramBotResult(true, "flow_bot", "https://x/hook", null));
        }

        public Task<DisconnectTelegramBotResult> DisconnectAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string> IssueGroupLinkCodeAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(issuedCode);

        public Task<IReadOnlyList<TelegramAnnouncementChannelDto>> ListAnnouncementChannelsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(channels);

        public Task RevokeAnnouncementChannelAsync(TenantId tenantId, TelegramAnnouncementChannelId channelId, PlatformActorId revokedByActorId, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }
}
