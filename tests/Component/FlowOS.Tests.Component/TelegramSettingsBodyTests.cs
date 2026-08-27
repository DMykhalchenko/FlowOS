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
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
            new Claim("platform_actor_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        Services.AddSingleton<ITelegramAdminClient>(new FakeTelegramAdminClient(status, channels ?? [], issuedCode));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<TelegramSettingsBody>());
    }

    private sealed class FakeTelegramAdminClient(
        TelegramBotStatusDto status,
        IReadOnlyList<TelegramAnnouncementChannelDto> channels,
        string issuedCode) : ITelegramAdminClient
    {
        public Task<TelegramBotStatusDto> GetStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult(status);

        public Task<ConnectTelegramBotResult> ConnectAsync(TenantId tenantId, string botToken, string webhookBaseUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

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
