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

// Meta v2 L2 (#10243) — «Facebook та Instagram» in «Канали простору»: one row, one sheet, the states of boards IntegrationsMeta,
// IntegrationsMetaOn and IntegrationsMetaNoPagesChoice / Role / Unread. One consent connects the Page and its Instagram account, so the sheet
// has one connect (/connect/meta/start) and one disconnect for both surfaces.
public sealed class MessengerSettingsBodyTests : FlowOSTestContext
{
    private static readonly DateTimeOffset ConnectedAt = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NothingConnected_OffersOneConnectToTheBusinessLoginDoor()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(NotConnected()));

        cut.WaitForAssertion(() =>
        {
            var connect = cut.Find("a[name=meta-connect]");
            Assert.Equal("/connect/meta/start", connect.GetAttribute("href"));
            Assert.Single(cut.FindAll(".msb-sheet a.msb-action"));
            Assert.DoesNotContain("/connect/messenger-page/", cut.Markup, StringComparison.Ordinal);
            Assert.Contains(Text(cut, "MetaSettings.Intro"), cut.Markup);
            Assert.Empty(cut.FindAll("[name=meta-disconnect]"));
        });
    }

    [Fact]
    public void PageAndInstagramConnected_NamesBoth_WithTheDate_AndOneDisconnect()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(
        [
            new MessengerPageStatusDto(MessengerSurface.Facebook, "Connected", null, "Простір Дихання", null, ConnectedAt),
            new MessengerPageStatusDto(MessengerSurface.Instagram, "Connected", null, "Простір Дихання", "prostir_dykhannia", ConnectedAt),
        ]));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Простір Дихання · @prostir_dykhannia", cut.Find("[name=meta-connected-sub]").TextContent.Trim());
            Assert.Contains("Простір Дихання", cut.Find("[name=meta-page-row]").TextContent);
            Assert.Contains("@prostir_dykhannia", cut.Find("[name=meta-instagram-row]").TextContent);
            Assert.Contains(Text(cut, "MetaSettings.ConnectedCount", 2), cut.Markup);
            Assert.Equal("/connect/meta/start", cut.Find("a[name=meta-choose-other]").GetAttribute("href"));
            Assert.Single(cut.FindAll("[name=meta-disconnect]"));
            Assert.Empty(cut.FindAll("a[name=meta-connect]"));
        });
    }

    [Fact]
    public void PageWithoutInstagram_ShowsOnlyThePageRow()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(
        [
            new MessengerPageStatusDto(MessengerSurface.Facebook, "Connected", null, "Простір Дихання", null, ConnectedAt),
            new MessengerPageStatusDto(MessengerSurface.Instagram, "NotConnected", null),
        ]));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Простір Дихання", cut.Find("[name=meta-connected-sub]").TextContent.Trim());
            Assert.Empty(cut.FindAll("[name=meta-instagram-row]"));
            Assert.Contains(Text(cut, "MetaSettings.ConnectedCount", 1), cut.Markup);
        });
    }

    [Fact]
    public void Disconnect_DisconnectsBothSurfaces()
    {
        var client = new FakeMessengerAdminClient(
        [
            new MessengerPageStatusDto(MessengerSurface.Facebook, "Connected", null, "P", null, ConnectedAt),
            new MessengerPageStatusDto(MessengerSurface.Instagram, "Connected", null, "P", "p_ig", ConnectedAt),
        ]);
        var cut = RenderWith(client);

        cut.WaitForAssertion(() => cut.Find("[name=meta-disconnect]").Click());

        cut.WaitForAssertion(() =>
            Assert.Equal([MessengerSurface.Instagram, MessengerSurface.Facebook], client.Disconnected));
    }

    // The three «Сторінок не знайдено» boards: each refusal of the door picks its own text and next step, and none of them sends the
    // person to the platform's administrator.
    [Theory]
    [InlineData("choice", "MetaSettings.NoPagesChoice", 2)]
    [InlineData("role", "MetaSettings.NoPagesRole", 2)]
    [InlineData("unread", "MetaSettings.NoPagesUnread", 0)]
    public void NoPagesReason_ShowsItsOwnCauseAndSteps(string reason, string causeKey, int steps)
    {
        var cut = RenderWith(new FakeMessengerAdminClient(NotConnected()), navigateBeforeRender: nav =>
            nav.NavigateTo(nav.GetUriWithQueryParameters(new Dictionary<string, object?> { ["meta"] = "error", ["reason"] = reason })));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(Text(cut, "MetaSettings.NoPages"), cut.Find("[name=meta-no-pages]").TextContent.Trim());
            Assert.Contains(Text(cut, causeKey), cut.Markup);
            Assert.Equal(steps, cut.FindAll(".msb-steps li").Count);
            Assert.Equal("/connect/meta/start", cut.Find("a[name=meta-reconnect]").GetAttribute("href"));
            Assert.DoesNotContain(Text(cut, "MessengerSettings.ConnectFailedRefused"), cut.Markup);
        });
    }

    // The control for the theorem above: the same `error` without a no-pages reason is not a «Сторінок не знайдено» board.
    [Theory]
    [InlineData("declined", "MessengerSettings.ConnectFailedDeclined")]
    [InlineData("session", "MessengerSettings.ConnectFailedSession")]
    [InlineData("refused", "MetaSettings.ConnectRefused")]
    [InlineData(null, "MessengerSettings.ConnectFailed")]
    public void OtherErrors_StayOnTheConnectBoard_WithTheirLine(string? reason, string messageKey)
    {
        var cut = RenderWith(new FakeMessengerAdminClient(NotConnected()), navigateBeforeRender: nav =>
            nav.NavigateTo(nav.GetUriWithQueryParameters(new Dictionary<string, object?> { ["meta"] = "error", ["reason"] = reason })));

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("[name=meta-no-pages]"));
            Assert.Contains(Text(cut, messageKey), cut.Markup);
            Assert.Single(cut.FindAll("a[name=meta-connect]"));
        });
    }

    [Fact]
    public void MetaAppNotConfigured_WithdrawsTheConnect_AndSaysWhy()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(NotConnected()), metaAppId: "", metaAppSecret: "");

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("a[name=meta-connect]"));
            Assert.Contains(Text(cut, "MessengerSettings.NotConfigured"), cut.Markup);
        });
    }

    [Fact]
    public void MetaAppIdWithoutSecret_IsTreatedAsUnconfigured()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(NotConnected()), metaAppSecret: "");

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("a[name=meta-connect]")));
    }

    [Fact]
    public async Task TheBodyIsOneRow_AndItsSheetClosesWithTheDoneKey()
    {
        var cut = RenderWith(new FakeMessengerAdminClient(NotConnected()));

        Assert.Single(cut.FindAll(".msb-sheet"));
        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();
        Assert.Equal("Done", Assert.Single(dock.Current!.Keys!).Label);

        await cut.InvokeAsync(() => dock.Current!.Keys![0].OnClick.InvokeAsync());

        Assert.Empty(cut.FindAll(".msb-sheet"));
        var row = cut.Find("[name=messenger-row]");
        Assert.Contains(Text(cut, "MetaSettings.RowName"), row.TextContent);
        Assert.Contains(Text(cut, "MetaSettings.RowSub"), row.TextContent);
    }

    private static MessengerPageStatusDto[] NotConnected() =>
    [
        new(MessengerSurface.Facebook, "NotConnected", null),
        new(MessengerSurface.Instagram, "NotConnected", null),
    ];

    private static string Text(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string key, params object[] args)
    {
        var localizer = cut.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<AdminResource>>();
        return args.Length == 0 ? localizer[key] : localizer[key, args];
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

        // bUnit locks the service collection the moment a service is first resolved, so navigate only after the registrations above.
        navigateBeforeRender?.Invoke(Services.GetRequiredService<NavigationManager>());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MessengerSettingsBody>());

        // The body is ONE row and everything else is in its sheet — open it (a connect round-trip opens it by itself).
        cut.WaitForAssertion(() => Assert.True(cut.FindAll("[name=messenger-row]").Count == 1 || cut.FindAll("section.flow-state-panel").Count == 1));
        if (cut.FindAll(".msb-sheet").Count == 0 && cut.FindAll("[name=messenger-row]").Count == 1)
            cut.Find("[name=messenger-row]").Click();
        return cut;
    }

    private sealed class FakeMessengerAdminClient(IReadOnlyList<MessengerPageStatusDto> statuses) : IMessengerAdminClient
    {
        public List<MessengerSurface> Disconnected { get; } = [];

        public Task<IReadOnlyList<MessengerPageStatusDto>> GetStatusAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(statuses);

        public Task<bool> DisconnectAsync(Guid tenantId, MessengerSurface surface, CancellationToken cancellationToken)
        {
            Disconnected.Add(surface);
            return Task.FromResult(true);
        }
    }
}
