using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Pages.Admin.Settings;
using FlowOS.Web.Components.Pages.Admin.Settings.Telegram;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// #1890 — /admin/settings migrated onto the shared SettingsDrum (base + Студія + Дисципліни +
// Сповіщення). Covers category rendering/switching and the retired sub-route redirects.
public sealed class AdminSettingsPageTests : FlowOSTestContext
{
    private readonly TenantId _tenantId = TenantId.New();

    public AdminSettingsPageTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
        Services.AddSingleton<IStudioSettingsClient>(new FakeStudioSettingsClient());
        Services.AddSingleton<ITelegramAdminClient>(new FakeTelegramAdminClient());
        Services.AddSingleton<IDisciplineTaxonomyReader>(new NullTaxonomyReader());
        Services.AddSingleton<AdminDisciplineGateState>();
        Services.AddSingleton<IAuthenticationSchemeProvider>(
            new AuthenticationSchemeProvider(Options.Create(new AuthenticationOptions())));
    }

    [Fact]
    public void NoActiveHardGate_DefaultsToAppearance_WithSecurityAsNextRingNeighbour()
    {
        var cut = RenderPage();

        // FlowRing only renders the active label + its immediate prev/next peeks (not all 5 at
        // once) — "appearance" is first, so its only visible neighbour is "security" (next).
        cut.WaitForAssertion(() => Assert.Contains("appearance-settings-body", cut.Markup));
        Assert.Contains("fr-active-label", cut.Markup);
        Assert.Single(cut.FindAll("[role=tablist]"));
    }

    [Fact]
    public void SwitchingToTelegram_RendersTelegramBody()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("appearance-settings-body", cut.Markup));

        var telegramButton = cut.FindAll("button, a").FirstOrDefault(b => b.TextContent.Contains("Telegram"));
        Assert.NotNull(telegramButton);
        telegramButton!.Click();

        cut.WaitForAssertion(() => Assert.Contains("BotFather", cut.Markup));
    }

    [Fact]
    public void DeepLink_ActiveStudio_OpensStudioCategory()
    {
        var cut = RenderPage(activeQuery: "studio");
        cut.WaitForAssertion(() => Assert.Contains("Business", cut.Markup));
    }

    [Fact]
    public void DeepLink_ActiveDisciplines_RendersOnlyOneCategoryStrip_NotTheStandaloneDisciplineGateDrum()
    {
        // #2019 — AdminDisciplinesSettingsBody used to embed the full <DisciplineGate> (which owns
        // its OWN category drum + dock), inside the settings drum's OWN ring — two tab strips
        // stacked. The disciplines body must own only the picker (DisciplineChips), not a second drum.
        var cut = RenderPage(activeQuery: "disciplines");
        cut.WaitForAssertion(() => Assert.Contains("fr-active-label", cut.Markup));

        Assert.Single(cut.FindAll("[role=tablist]"));
        Assert.Empty(cut.FindAll(".disc-gate"));
        Assert.Empty(cut.FindAll(".fdrum"));
    }

    [Fact]
    public void OldStudioRoute_RedirectsToDrumWithActiveStudio()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, MakeAuthState())
            .AddChildContent<StudioSettingsPage>());

        cut.WaitForAssertion(() => Assert.EndsWith("/admin/settings?active=studio", nav.Uri));
    }

    [Fact]
    public void OldTelegramRoute_RedirectsToDrumWithActiveTelegram()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, MakeAuthState())
            .AddChildContent<TelegramSettingsPage>());

        cut.WaitForAssertion(() => Assert.EndsWith("/admin/settings?active=telegram", nav.Uri));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(string? activeQuery = null)
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        if (activeQuery is not null)
            nav.NavigateTo($"/admin/settings?active={activeQuery}");

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, MakeAuthState())
            .AddChildContent<SettingsPage>());
    }

    private Task<AuthenticationState> MakeAuthState()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("tenant_id", _tenantId.Value.ToString()),
        ], "test"));
        return Task.FromResult(new AuthenticationState(user));
    }

    private sealed class NullTaxonomyReader : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = "wood";
            return true;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => [];
    }

    private sealed class FakeStudioSettingsClient : IStudioSettingsClient
    {
        public Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<StudioSettingsDto?>(new StudioSettingsDto(
                "Studio", null, null, null, null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false));

        public Task UpdateAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? telephone, string? googleBusinessProfileUrl, string timeZoneId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<string>>(["Yoga"]);

        public Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    private sealed class FakeTelegramAdminClient : ITelegramAdminClient
    {
        public Task<TelegramBotStatusDto> GetStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult(new TelegramBotStatusDto(IsConnected: false, BotUsername: null, WebhookUrl: null, Status: "Not connected"));

        public Task<ConnectTelegramBotResult> ConnectAsync(TenantId tenantId, string botToken, string webhookBaseUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<DisconnectTelegramBotResult> DisconnectAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
