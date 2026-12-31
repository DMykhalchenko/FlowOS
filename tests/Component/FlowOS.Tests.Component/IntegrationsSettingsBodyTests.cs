// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Security.Claims;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #3173 — IntegrationsSettingsBody rides the flat/line canon (component-canon §1.3/§2/§4a), the twin of
// MessengerSettingsBody/TelegramSettingsBody. Same test shape as MessengerSettingsBodyTests: a fake
// client, a query-string round-trip round for the connect result, one Connect-vs-Revoke action per row.
public sealed class IntegrationsSettingsBodyTests : FlowOSTestContext
{
    private static TenantIntegrationAdminItem GoogleCalendarSync(
        string status = "Inactive", bool canConnect = true, bool canRevoke = false, bool isCapabilityEnabled = true)
        => new("Google", "CalendarSync", status, null, null, isCapabilityEnabled, canRevoke, canRevoke, canConnect);

    private static TenantIntegrationAdminItem MetaMessaging(bool canConnect = true, bool canRevoke = false)
        => new("Meta", "Messaging", "Inactive", null, null, true, canRevoke, canRevoke, canConnect);

    [Fact]
    public void NotConnectedGoogleCalendarSync_RendersConnectLink()
    {
        var cut = RenderWith(new FakeIntegrationsAdminClient([GoogleCalendarSync()]));

        cut.WaitForAssertion(() =>
        {
            // Board Integrations (#8318): the Google connect action is the pill of the row «Google Календар» in the block «Календар».
            var link = Assert.Single(cut.FindAll("a.isb-pill"));
            Assert.Equal("/connect/integrations/google-calendar/start", link.GetAttribute("href"));
        });
    }

    [Fact]
    public void CalendarBlock_IsFirst_WithTheGoogleRow_AndTheICalRow_AndGoogleIsNotListedTwice()
    {
        var cut = RenderWith(new FakeIntegrationsAdminClient([GoogleCalendarSync(), MetaMessaging(canConnect: false)]));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Calendar", cut.Find(".isb-cal .isb-eyebrow").TextContent);
            Assert.Contains("Google Calendar", cut.Find("[name=google-calendar-row]").TextContent);
            Assert.NotNull(cut.Find("[name=ical-row]"));
            Assert.Contains("iCal link", cut.Find("[name=ical-row]").TextContent);
            Assert.Empty(cut.FindAll(".isb-grp[aria-label=Google] .isb-row"));
        });
    }

    // Board Integrations (#8318, layer 4; Danylo): «Інші підключення» — rows «назва · провайдер · стан»; a row opens its sheet only when the sheet has something to do.
    [Fact]
    public void OtherConnections_ListsTheRows_AndOnlyAnActionableRowOpensASheetWithItsAction()
    {
        var social = new TenantIntegrationAdminItem("Google", "SocialLogin", "Active", null, null, true, true, true, false);
        var webhooks = new TenantIntegrationAdminItem("Google", "WebhookEvents", "Inactive", null, null, false, false, false, false);
        var cut = RenderWith(new FakeIntegrationsAdminClient([social, webhooks]), part: IntegrationsSettingsBody.IntegrationsPart.Others);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[name^=other-]").Count));
        Assert.Equal("Other connections", cut.Find(".isb-grp .isb-eyebrow").TextContent);
        Assert.Empty(cut.FindAll(".isb-sheet"));
        var openable = Assert.Single(cut.FindAll(".isb-line-open[name^=other-]"));

        openable.Click();

        Assert.Single(cut.FindAll(".isb-sheet"));
        Assert.Contains(cut.FindAll(".isb-sheet button"), b => b.TextContent.Contains("Disconnect", StringComparison.OrdinalIgnoreCase));
    }

    // #11449 L3: «Інші підключення» read in the order of the labels the rows show («Вхід через соцмережу», «Конверсії реклами», «Повідомлення»), not of the provider and capability keys.
    [Fact]
    public void OtherConnections_ReadInTheOrderOfTheCapabilityLabels_NotTheProviderAndCapabilityKeys()
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("uk");
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            var items = new[]
            {
                new TenantIntegrationAdminItem("Acme", "Messaging", "Inactive", null, null, false, false, false, false),
                new TenantIntegrationAdminItem("Google", "AdsConversion", "Inactive", null, null, false, false, false, false),
                new TenantIntegrationAdminItem("Google", "SocialLogin", "Active", null, null, true, true, true, false),
            };
            var cut = RenderWith(new FakeIntegrationsAdminClient(items), part: IntegrationsSettingsBody.IntegrationsPart.Others);

            cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[name^=other-]").Count));
            Assert.Equal(
                ["Вхід через соцмережу", "Конверсії реклами", "Повідомлення"],
                cut.FindAll("[name^=other-] .isb-line-name").Select(n => n.TextContent.Trim()).ToArray());
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUi;
        }
    }

    // Meta v2 L2 (#10243, meta-integration-v2.md §3.7): «Конверсії реклами», «Бізнес-профіль» and «Імпорт лідів» of Meta give way to the one
    // «Facebook та Instagram» row in «Канали простору» — no Meta row is listed here. The Google row is the control: the filter is by provider.
    [Fact]
    public void OtherConnections_ListNoMetaRow()
    {
        var social = new TenantIntegrationAdminItem("Google", "SocialLogin", "Active", null, null, true, true, true, false);
        var meta = new[] { "AdsConversion", "BusinessProfile", "LeadImport", "Messaging" }
            .Select(c => new TenantIntegrationAdminItem("Meta", c, "Inactive", null, null, false, false, false, false));
        var cut = RenderWith(new FakeIntegrationsAdminClient([social, .. meta]), part: IntegrationsSettingsBody.IntegrationsPart.Others);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[name^=other-]")));
        Assert.Equal("other-Google:SocialLogin", cut.Find("[name^=other-]").GetAttribute("name"));
    }

    [Fact]
    public void ConnectedGoogleCalendarSync_ShowsRevoke_NoConnectLink()
    {
        var cut = RenderWith(new FakeIntegrationsAdminClient([GoogleCalendarSync(status: "Active", canConnect: false, canRevoke: true)]));

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("a.isb-pill, a.isb-connect"));
            Assert.Contains(cut.FindAll("button"), b => b.TextContent.Contains("Disconnect", StringComparison.OrdinalIgnoreCase));
            Assert.Contains("connected", cut.Find("[name=google-calendar-row]").TextContent);
        });
    }

    // #5804, owner ruling 2026-09-17 — Meta/Messaging's real connect surface is the Messenger settings
    // tab (a separate aggregate); showing it here too would read Не під'єднано forever after a studio
    // connects via Messenger, so IntegrationsSettingsBody filters the row out entirely rather than
    // rendering it with a dead or misleading action.
    [Fact]
    public void MetaMessaging_IsFilteredOut_RendersNoRow()
    {
        var cut = RenderWith(new FakeIntegrationsAdminClient([MetaMessaging(canConnect: true), GoogleCalendarSync()]));

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain(cut.FindAll(".isb-grp"), g => g.GetAttribute("aria-label") == "Meta");
            Assert.DoesNotContain(cut.FindAll("a.isb-connect, a.isb-pill"), a => a.GetAttribute("href") != "/connect/integrations/google-calendar/start");
        });
    }

    [Fact]
    public void ConnectResult_Connected_ShowsSuccessMessage()
    {
        var cut = RenderWith(
            new FakeIntegrationsAdminClient([GoogleCalendarSync(status: "Active", canConnect: false, canRevoke: true)]),
            navigateBeforeRender: nav => nav.NavigateTo(nav.GetUriWithQueryParameter("google", "connected")));

        cut.WaitForAssertion(() =>
        {
            var localized = ResolveAdminResourceString(cut, "IntegrationsSettings.ConnectFailed"); // sanity: resource resolves
            Assert.NotEmpty(localized);
            Assert.Contains("flow-inline-message-success", cut.Markup);
        });
    }

    [Theory]
    [InlineData("declined", "IntegrationsSettings.ConnectFailedDeclined")]
    [InlineData("session", "IntegrationsSettings.ConnectFailedSession")]
    [InlineData("refused", "IntegrationsSettings.ConnectFailedRefused")]
    public void ConnectResult_ErrorWithReason_ShowsReasonSpecificMessage(string reason, string expectedResourceKey)
    {
        var cut = RenderWith(
            new FakeIntegrationsAdminClient([GoogleCalendarSync()]),
            navigateBeforeRender: nav => nav.NavigateTo(nav.GetUriWithQueryParameters(
                new Dictionary<string, object?> { ["google"] = "error", ["reason"] = reason })));

        cut.WaitForAssertion(() =>
        {
            var localized = ResolveAdminResourceString(cut, expectedResourceKey);
            Assert.Contains(localized, cut.Markup);
        });
    }

    [Fact]
    public void ConnectResult_Unconfigured_ShowsUnconfiguredMessage()
    {
        var cut = RenderWith(
            new FakeIntegrationsAdminClient([GoogleCalendarSync()]),
            navigateBeforeRender: nav => nav.NavigateTo(nav.GetUriWithQueryParameter("google", "unconfigured")));

        cut.WaitForAssertion(() =>
        {
            var localized = ResolveAdminResourceString(cut, "IntegrationsSettings.ConnectUnconfigured");
            Assert.Contains(localized, cut.Markup);
        });
    }

    private static string ResolveAdminResourceString(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string key)
    {
        var localizer = cut.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<AdminResource>>();
        return localizer[key];
    }

    private static TenantIntegrationAdminItem GoogleBusinessProfile(bool connected = false)
        => new("Google", "BusinessProfile", connected ? "Active" : "Inactive", null, null, true, connected, connected, !connected);

    // #8318, board Integrations: «Застосунки» leads «Інші підключення» and says whose work they are.
    [Fact]
    public void AppsRow_IsFirstUnderTheOtherConnections()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.DeveloperPlatformStudioApps));

        var cut = RenderWith(new FakeIntegrationsAdminClient([GoogleBusinessProfile() with { Capability = "Analytics" }]), part: IntegrationsSettingsBody.IntegrationsPart.Others);

        cut.WaitForAssertion(() => Assert.Equal("studio-apps-row", cut.FindAll(".isb-grp .isb-line")[0].GetAttribute("name")));
        Assert.Equal(ResolveAdminResourceString(cut, "Settings.Apps.RowSub"), cut.Find("[name=studio-apps-row] .isb-line-sub").TextContent);
    }

    // #10258 (G4), board IntegrationsGoogleBusiness*: the Business Profile is its own group «Google» with one row, and its sheet leads to the profile connect.
    [Fact]
    public void GoogleBusinessProfile_FlagOn_IsItsOwnGroupWithARowAndASheetWithTheConnectLink()
    {
        var cut = RenderWith(new FakeIntegrationsAdminClient([GoogleBusinessProfile()]), part: IntegrationsSettingsBody.IntegrationsPart.Others, businessProfileFlag: true);

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[name=google-business-row]")));
        Assert.Empty(cut.FindAll("[name^=other-]"));
        Assert.Equal("Google", cut.Find(".isb-grp[aria-label=Google] .isb-eyebrow").TextContent);

        cut.Find("[name=google-business-row]").Click();

        Assert.Equal("/connect/integrations/google-business/start", Assert.Single(cut.FindAll(".isb-sheet a.isb-connect")).GetAttribute("href"));
    }

    [Fact]
    public void GoogleBusinessProfile_Connected_OffersDisconnectInsteadOfConnect()
    {
        var cut = RenderWith(new FakeIntegrationsAdminClient([GoogleBusinessProfile(connected: true)]), part: IntegrationsSettingsBody.IntegrationsPart.Others, businessProfileFlag: true);

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[name=google-business-row]")));
        cut.Find("[name=google-business-row]").Click();

        Assert.Empty(cut.FindAll(".isb-sheet a.isb-connect"));
        Assert.Contains(cut.FindAll(".isb-sheet button"), b => b.TextContent.Contains("Disconnect", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void GoogleBusinessProfile_FlagOff_IsNotListedAnywhere()
    {
        var social = new TenantIntegrationAdminItem("Google", "SocialLogin", "Active", null, null, true, true, true, false);
        var cut = RenderWith(new FakeIntegrationsAdminClient([social, GoogleBusinessProfile()]), part: IntegrationsSettingsBody.IntegrationsPart.Others);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[name^=other-]")));
        Assert.Empty(cut.FindAll("[name=google-business-row]"));
    }

    // Board IntegrationsGoogleBusinessImport: «Взяти з Google» on the connected sheet reads the profile and offers its name, address and phone, each its own switch.
    [Fact]
    public void GoogleBusinessProfile_Connected_TakeOpensTheFieldChoiceWithTheProfileValues()
    {
        var import = NSubstitute.Substitute.For<FlowOS.Web.Admin.IGoogleBusinessImportClient>();
        import.GetPreviewAsync(NSubstitute.Arg.Any<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId>(), NSubstitute.Arg.Any<CancellationToken>())
            .Returns(new FlowOS.Web.Admin.GoogleBusinessImportPreview("Простір Дихання", "вул. Петра Сагайдачного, 12", "Київ", "+380 67 123 45 67"));
        var cut = RenderWith(new FakeIntegrationsAdminClient([GoogleBusinessProfile(connected: true)]), part: IntegrationsSettingsBody.IntegrationsPart.Others, businessProfileFlag: true, businessImport: import);

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[name=google-business-row]")));
        cut.Find("[name=google-business-row]").Click();
        cut.Find("[name=gbp-take]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Простір Дихання", cut.Find("[name=gbp-take-name]").TextContent);
            Assert.Contains("вул. Петра Сагайдачного, 12, Київ", cut.Find("[name=gbp-take-address]").TextContent);
            Assert.Contains("+380 67 123 45 67", cut.Find("[name=gbp-take-phone]").TextContent);
            Assert.Equal(3, cut.FindAll(".isb-sheet [role=switch][aria-checked=true]").Count);
        });

        cut.Find("[name=gbp-take-phone] [role=switch]").Click();

        Assert.Equal(2, cut.FindAll(".isb-sheet [role=switch][aria-checked=true]").Count);
    }

    [Fact]
    public void GoogleBusinessProfile_Connected_WhenGoogleRefuses_SaysSoAndOffersNoChoice()
    {
        var import = NSubstitute.Substitute.For<FlowOS.Web.Admin.IGoogleBusinessImportClient>();
        import.GetPreviewAsync(NSubstitute.Arg.Any<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId>(), NSubstitute.Arg.Any<CancellationToken>())
            .Returns<FlowOS.Web.Admin.GoogleBusinessImportPreview?>(_ => throw new InvalidOperationException("integration.google_business_request_failed: 429"));
        var cut = RenderWith(new FakeIntegrationsAdminClient([GoogleBusinessProfile(connected: true)]), part: IntegrationsSettingsBody.IntegrationsPart.Others, businessProfileFlag: true, businessImport: import);

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[name=google-business-row]")));
        cut.Find("[name=google-business-row]").Click();
        cut.Find("[name=gbp-take]").Click();

        cut.WaitForAssertion(() => Assert.Contains("Couldn't read the business profile", cut.Find(".isb-sheet .isb-meta-err").TextContent));
        Assert.Empty(cut.FindAll("[role=switch]"));
    }

    // #13976, boards IntegrationsMore and IntegrationsAds: the row «Ad conversions · Meta · not connected ›» stands even when the space has no other connection, opens its sheet for the SPACE, and says the new state after a connect.
    [Fact]
    public async Task AdConversions_HasItsRowAndSheet_ForTheSpace()
    {
        var ads = new FakeAdsConversionsClient(enabled: true);
        var cut = RenderWith(new FakeIntegrationsAdminClient([]), part: IntegrationsSettingsBody.IntegrationsPart.Others, ads: ads);

        cut.WaitForAssertion(() => Assert.Equal("Not connected", cut.Find("[name=ads-conversions-row] .isb-line-state").TextContent));
        cut.Find("[name=ads-conversions-row]").Click();
        cut.Find("[name=ads-dataset-id]").Change("123");
        cut.Find("[name=ads-token]").Change("EAAB");
        await cut.InvokeAsync(() => Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys!.Single().OnClick.InvokeAsync());

        Assert.NotNull(Assert.Single(ads.Connects).Owner.Space);
        cut.WaitForAssertion(() => Assert.Equal("Connected", cut.Find("[name=ads-conversions-row] .isb-line-state").TextContent));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AdConversions_HasNoRow_WithTheFlagOff_OrForAPersonWhoMayNotActForTheSpace(bool enabled)
    {
        var cut = RenderWith(new FakeIntegrationsAdminClient([]), part: IntegrationsSettingsBody.IntegrationsPart.Others, ads: new FakeAdsConversionsClient(enabled) { View = null });

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".isb-empty")));
        Assert.Empty(cut.FindAll("[name=ads-conversions-row]"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWith(
        FakeIntegrationsAdminClient client,
        Action<NavigationManager>? navigateBeforeRender = null,
        IntegrationsSettingsBody.IntegrationsPart part = IntegrationsSettingsBody.IntegrationsPart.Calendar,
        bool businessProfileFlag = false,
        FlowOS.Web.Admin.IGoogleBusinessImportClient? businessImport = null,
        FakeAdsConversionsClient? ads = null)
    {
        if (ads is not null)
            Services.AddSingleton<FlowOS.Web.Integrations.IAdsConversionsClient>(ads);

        if (businessImport is not null)
            Services.AddSingleton(businessImport);

        if (businessProfileFlag)
            Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
                new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.IntegrationsGoogleBusinessProfile));

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
            new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        Services.AddSingleton<IIntegrationsAdminClient>(client);

        // Navigating (which resolves NavigationManager from Services) must happen AFTER the AddSingleton
        // call above and BEFORE Render — bUnit locks the service collection against further registration
        // the moment any service is first resolved (same ordering MessengerSettingsBodyTests documents).
        navigateBeforeRender?.Invoke(Services.GetRequiredService<NavigationManager>());

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<IntegrationsSettingsBody>(c => c.Add(x => x.Part, part)));
    }

    private sealed class FakeIntegrationsAdminClient(IReadOnlyList<TenantIntegrationAdminItem> items) : IIntegrationsAdminClient
    {
        public Task<IReadOnlyList<TenantIntegrationAdminItem>> GetStatusAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(items);

        public Task<bool> RevokeAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, string provider, string capability, CancellationToken cancellationToken)
            => Task.FromResult(true);
    }
}
