using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #8318 (boards Integrations, IntegrationsTelegramOff/Token/How/On/OnError/Channel/Revoke/Disconnect) — the row «Telegram-бот» of the block «Канали простору»: off, a pill opens the token sheet; on,
// «підключено · @username ›» opens the bot's sheet (state in words, «Канали · N», «Відкликати», «+ Додати канал», «Відключити бота»); each destructive step is one confirmation sheet.
// The sheet's one round key lives on the dock. Before #8318 the body was flat sections with inline buttons (#2193, #4529, #5574 — the token field gating, kept below).
public sealed class TelegramSettingsBodyTests : FlowOSTestContext
{
    private static readonly TelegramBotStatusDto Off = new(false, null, null, "NotConfigured");
    private static readonly TelegramBotStatusDto On = new(true, "flow_bot", "https://x/hook", "Connected");
    private static readonly TelegramBotStatusDto Broken = new(true, "flow_bot", "https://x/hook", "Error");

    private static TelegramAnnouncementChannelDto Channel(string title, TelegramAnnouncementChannelStatus status = TelegramAnnouncementChannelStatus.Active) =>
        new(Guid.NewGuid(), Guid.NewGuid(), 123L, title, status, new PlatformActorId(Guid.NewGuid()), DateTimeOffset.UtcNow, null, null, null);

    [Fact]
    public void NotConnected_ShowsTheRowWithAPill_AndNoSheetUntilItIsPressed()
    {
        var cut = RenderWith(Off);

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[name=telegram-connect]")));
        Assert.Contains("token from @BotFather", cut.Markup);
        Assert.Empty(cut.FindAll(".tsb-sheet"));
        Assert.Empty(cut.FindAll(".flow-panel"));
    }

    [Fact]
    public void NotConnected_ThePill_OpensTheTokenSheet_WhoseKeyIsDeadUntilATokenIsTyped_NoBlur()
    {
        var cut = RenderWith(Off);
        cut.WaitForAssertion(() => cut.Find("[name=telegram-connect]"));

        cut.Find("[name=telegram-connect]").Click();

        Assert.Single(cut.FindAll(".tsb-sheet"));
        Assert.Single(cut.FindAll(".tsb-grp .lf input.lf-input, .tsb-sheet .lf input.lf-input"));
        var key = Assert.Single(Dock.Current!.Keys!);
        Assert.Equal("Connect", key.Label);
        Assert.False(key.Enabled);

        // #5574 — the key enables from the raw per-keystroke value alone; nothing here ever calls Change().
        cut.Find("input.lf-input").Input("123456:AA-bot-token");

        Assert.True(Dock.Current!.Keys![0].Enabled);
    }

    // #5574 (review) — a commit must WIN over an earlier keystroke: a password manager dispatching only `change` must still take effect.
    [Fact]
    public async Task Connect_UsesTheCommittedValue_WhenChangeFollowsAnEarlierInput()
    {
        var client = new FakeTelegramAdminClient(Off, [], "TEST-CODE");
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => cut.Find("[name=telegram-connect]"));
        cut.Find("[name=telegram-connect]").Click();

        var field = cut.Find("input.lf-input");
        field.Input("typed-then-overwritten");
        field.Change("autofilled-token");

        await cut.InvokeAsync(() => Dock.Current!.Keys![0].OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal("autofilled-token", client.LastToken));
    }

    [Fact]
    public async Task Connect_Success_SubmitsTheTypedToken_ClosesTheSheet_AndTheRowReadsConnected()
    {
        var client = new FakeTelegramAdminClient(Off, [], "TEST-CODE");
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => cut.Find("[name=telegram-connect]"));
        cut.Find("[name=telegram-connect]").Click();

        cut.Find("input.lf-input").Change("secret-token");
        await cut.InvokeAsync(() => Dock.Current!.Keys![0].OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(client.ConnectCalled));
        Assert.Equal("secret-token", client.LastToken);
        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".tsb-sheet"));
            Assert.Contains("connected", cut.Find("[name=telegram-row]").TextContent);
            Assert.Contains("@flow_bot", cut.Find("[name=telegram-row]").TextContent);
        });
    }

    [Fact]
    public async Task TokenSheet_HowToGetAToken_ShowsThreeSteps_AndItsKeyGoesBackToTheToken()
    {
        var cut = RenderWith(Off);
        cut.WaitForAssertion(() => cut.Find("[name=telegram-connect]"));
        cut.Find("[name=telegram-connect]").Click();

        cut.Find("[name=telegram-how]").Click();

        Assert.Equal(3, cut.FindAll(".tsb-steps li").Count);
        Assert.Empty(cut.FindAll("input.lf-input"));
        Assert.Equal("Done", Dock.Current!.Keys![0].Label);

        await cut.InvokeAsync(() => Dock.Current!.Keys![0].OnClick.InvokeAsync());

        Assert.NotEmpty(cut.FindAll("input.lf-input"));
    }

    [Fact]
    public void Connected_TheRowSaysConnectedWithTheUsername_AndOpensTheBotsSheetWithTheStateInWords()
    {
        var cut = RenderWith(On, channels: [Channel("Синтез · клієнти")]);
        cut.WaitForAssertion(() => cut.Find("[name=telegram-row]"));
        Assert.Contains("@flow_bot", cut.Find("[name=telegram-row]").TextContent);
        Assert.Empty(cut.FindAll("input.lf-input"));

        cut.Find("[name=telegram-row]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("working", cut.Find(".tsb-sheet-state").TextContent);
            Assert.Contains("Channels · 1", cut.Markup);
            Assert.Contains("Синтез · клієнти", cut.Markup);
            Assert.Single(cut.FindAll(".tsb-row-action.destructive"));
        });
        Assert.Empty(cut.FindAll("[name=telegram-support]"));   // the webhook is technical: not in the ordinary state
        Assert.DoesNotContain("https://x/hook", cut.Markup);
    }

    [Fact]
    public void Broken_TheStateIsSaidInWords_AndTheWebhookIsBehindAFoldedLineForSupport()
    {
        var cut = RenderWith(Broken);
        cut.WaitForAssertion(() => cut.Find("[name=telegram-row]"));
        Assert.Contains("messages are not arriving", cut.Find("[name=telegram-row]").TextContent);

        cut.Find("[name=telegram-row]").Click();

        cut.WaitForAssertion(() => Assert.Contains("messages are not arriving", cut.Find(".tsb-sheet-state").TextContent));
        Assert.DoesNotContain("https://x/hook", cut.Markup);

        cut.Find("[name=telegram-support]").Click();

        Assert.Contains("https://x/hook", cut.Markup);
    }

    [Fact]
    public void Connected_NoChannels_SaysSo()
    {
        var cut = RenderWith(On);
        cut.WaitForAssertion(() => cut.Find("[name=telegram-row]"));

        cut.Find("[name=telegram-row]").Click();

        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(".tsb-empty"), e => e.TextContent.Contains("No groups registered yet")));
    }

    [Fact]
    public void RevokedChannels_AreFilteredOut()
    {
        var cut = RenderWith(On, channels: [Channel("Old group", TelegramAnnouncementChannelStatus.Revoked)]);
        cut.WaitForAssertion(() => cut.Find("[name=telegram-row]"));

        cut.Find("[name=telegram-row]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("Old group", cut.Markup);
            Assert.Contains(cut.FindAll(".tsb-empty"), e => e.TextContent.Contains("No groups registered yet"));
        });
    }

    // D52-X6 (#11183, D52-K19, boards IntegrationsTelegramOn*): adding a channel is dock key 1 and «Готово» key 3 — no line at the end of the list of channels, with channels or without.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheBotSheet_HasTwoDockKeys_AddAChannelThenDone_AndNoAddLineInItsBody(bool withChannels)
    {
        var channel = Channel("Синтез · клієнти");
        var cut = RenderWith(On, channels: withChannels ? [channel] : []);
        cut.WaitForAssertion(() => cut.Find("[name=telegram-row]"));

        cut.Find("[name=telegram-row]").Click();

        cut.WaitForAssertion(() => cut.Find("[name=telegram-disconnect]"));
        Assert.Equal(["Add a channel", "Done"], Dock.Current!.Keys!.Select(k => k.Label).ToArray());
        Assert.Equal("plus", Dock.Current!.Keys![0].IconName);
        Assert.Empty(cut.FindAll("[name=telegram-add-channel]"));
    }

    // #12732, boards DeskIntegrationsTelegramToken / DeskIntegrationsTelegramHow: from 768 px the shared dock is not drawn, so the token sheet and its «how» step draw their own key.
    [Fact]
    public void TheTokenSheet_AndItsHowStep_DrawTheirOwnKeyAsThePanelFoot()
    {
        var cut = RenderWith(Off);
        cut.WaitForAssertion(() => cut.Find("[name=telegram-connect]"));
        cut.Find("[name=telegram-connect]").Click();

        Assert.Equal(["Connect"], cut.Find(".tsb-sheet .fpa").QuerySelectorAll(".fpa-key").Select(k => k.GetAttribute("aria-label")!).ToArray());

        cut.Find("[name=telegram-how]").Click();

        Assert.Equal(["Done"], cut.Find(".tsb-sheet .fpa").QuerySelectorAll(".fpa-key").Select(k => k.GetAttribute("aria-label")!).ToArray());
    }

    // #11183, board DeskIntegrationsTelegramOn: from 1024 px the shared dock is not drawn, so the sheet must draw its own two keys as the foot of its panel — measured on staging 2026-11-23, build 95ba0a472: the keys
    // were in the dock state and in the DOM, and the sheet stood over them.
    [Fact]
    public void TheBotSheet_DrawsItsTwoKeysAsItsOwnPanelFoot()
    {
        var cut = RenderWith(On, channels: [Channel("Синтез · клієнти")]);
        cut.WaitForAssertion(() => cut.Find("[name=telegram-row]"));

        cut.Find("[name=telegram-row]").Click();

        cut.WaitForAssertion(() => cut.Find("[name=telegram-disconnect]"));
        var foot = cut.Find(".tsb-sheet .fpa");
        Assert.Equal(["Add a channel", "Done"], foot.QuerySelectorAll(".fpa-key").Select(k => k.GetAttribute("aria-label")!).ToArray());
    }

    [Fact]
    public async Task AddChannel_StepGeneratesTheCode_AndShowsTheCommandWithACopyControl()
    {
        var cut = RenderWith(On, channels: [], issuedCode: "7F3K-9QRT");
        cut.WaitForAssertion(() => cut.Find("[name=telegram-row]"));
        cut.Find("[name=telegram-row]").Click();
        cut.WaitForAssertion(() => cut.Find("[name=telegram-disconnect]"));

        await cut.InvokeAsync(() => Dock.Current!.Keys!.Single(k => k.Label == "Add a channel").OnClick.InvokeAsync());
        cut.Find("[name=telegram-generate]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("/confirm 7F3K-9QRT", cut.Markup);
            Assert.Single(cut.FindAll(".tsb-copy"));
        });
    }

    [Fact]
    public async Task Revoke_AsksOnceInItsOwnSheet_ThenTheKeyRevokes_AndTheBotsSheetIsBack()
    {
        var channel = Channel("Синтез · клієнти");
        var client = new FakeTelegramAdminClient(On, [channel], "TEST-CODE");
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => cut.Find("[name=telegram-row]"));
        cut.Find("[name=telegram-row]").Click();
        cut.WaitForAssertion(() => cut.Find($"[name=telegram-revoke-{channel.Id}]"));

        cut.Find($"[name=telegram-revoke-{channel.Id}]").Click();

        Assert.Contains("Синтез · клієнти", cut.Find(".tsb-sheet-title").TextContent);
        Assert.Null(client.RevokedChannel);
        await cut.InvokeAsync(() => Dock.Current!.Keys![0].OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(channel.Id, client.RevokedChannel));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".tsb-row-action.destructive")));
    }

    [Fact]
    public async Task Disconnect_AsksOnceSayingTheConsequence_ThenTheRowIsOffAgain()
    {
        var client = new FakeTelegramAdminClient(On, [], "TEST-CODE");
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => cut.Find("[name=telegram-row]"));
        cut.Find("[name=telegram-row]").Click();
        cut.WaitForAssertion(() => cut.Find("[name=telegram-disconnect]"));

        cut.Find("[name=telegram-disconnect]").Click();

        Assert.Contains("Students will stop receiving messages in Telegram.", cut.Markup);
        Assert.False(client.DisconnectCalled);
        await cut.InvokeAsync(() => Dock.Current!.Keys![0].OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(client.DisconnectCalled));
        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".tsb-sheet"));
            Assert.NotNull(cut.Find("[name=telegram-connect]"));
        });
    }

    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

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

    private sealed class FakeTelegramAdminClient(
        TelegramBotStatusDto status,
        IReadOnlyList<TelegramAnnouncementChannelDto> channels,
        string issuedCode) : ITelegramAdminClient
    {
        private TelegramBotStatusDto _status = status;
        private IReadOnlyList<TelegramAnnouncementChannelDto> _channels = channels;

        public bool ConnectCalled { get; private set; }
        public bool DisconnectCalled { get; private set; }
        public string? LastToken { get; private set; }
        public Guid? RevokedChannel { get; private set; }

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
        {
            DisconnectCalled = true;
            _status = new TelegramBotStatusDto(false, null, null, "NotConfigured");
            return Task.FromResult(new DisconnectTelegramBotResult(true, null));
        }

        public Task<string> IssueGroupLinkCodeAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(issuedCode);

        public Task<IReadOnlyList<TelegramAnnouncementChannelDto>> ListAnnouncementChannelsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(_channels);

        public Task RevokeAnnouncementChannelAsync(TenantId tenantId, TelegramAnnouncementChannelId channelId, PlatformActorId revokedByActorId, CancellationToken cancellationToken)
        {
            RevokedChannel = channelId.Value;
            _channels = [.. _channels.Where(c => c.Id != channelId.Value)];
            return Task.CompletedTask;
        }
    }
}
