using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Shared.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Radzen;

namespace FlowOS.Tests.Component;

public sealed class StudioSettingsPageTests : FlowOSTestContext
{
    private readonly FakeStudioSettingsClient _settingsClient = new();

    public StudioSettingsPageTests()
    {
        Services.AddRadzenComponents();
        Services.AddSingleton<IStudioSettingsClient>(_settingsClient);
        Services.AddSingleton<ICityReference>(JsonCityReference.FromJson("""
            { "version": "v1", "cities": [
              { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [],
                "districts": [ { "slug": "tsentr", "nameUk": "Центр", "locativeUk": "в центрі" }, { "slug": "podil", "nameUk": "Поділ", "locativeUk": "на Подолі" } ] },
              { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] } ] }
            """));
    }

    // DEC-289 item 5 (D31-L1, #7521) — the sign-in provider switch is named by the provider's own name, the title of its row.
    [Fact]
    public void SocialSignInSwitch_IsNamedByTheProvider()
    {
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", null, null, null, null, "UTC", IsGoogleSignInEnabled: true, IsFacebookSignInEnabled: true);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Google"));

        var cut = RenderStudioSettingsPage(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Equal("Google", Assert.Single(cut.FindAll("button[role='switch']")).GetAttribute("aria-label")));
    }

    [Fact]
    public void SocialSignIn_RendersSwitch_OnlyForConfiguredProvider_AndTogglesThroughClient()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", null, null, null, null, "UTC", IsGoogleSignInEnabled: true, IsFacebookSignInEnabled: true);
        // Only Google's credentials are configured (its scheme is registered); Facebook is not.
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Google"));

        var cut = RenderStudioSettingsPage(tenantId);

        cut.WaitForAssertion(() =>
        {
            // Google provider row renders with a canon Switch (role=switch), not a destructive button.
            Assert.Contains("Google", cut.Markup);
            Assert.Contains("role=\"switch\"", cut.Markup);
            // Facebook sign-in is not configured → exactly one switch (Google's) — "Facebook" the WORD
            // can legitimately still appear elsewhere on the page (the Соцмережі network label, #5499),
            // so the scoped check is the switch count, not a substring search over the whole markup.
            Assert.Single(cut.FindAll("button[role='switch']"));
            // No pill badge (§4 — status is colour + text, never a filled pill).
            Assert.DoesNotContain("flow-badge", cut.Markup);
            // No legacy server-side form-post path.
            Assert.DoesNotContain("/account/google-sign-in-enabled", cut.Markup);
        });

        cut.Find("button[role=\"switch\"]").Click();

        cut.WaitForAssertion(() => Assert.False(_settingsClient.GoogleEnabled));
    }

    // #7444, DEC-259 — a ready colour saves itself on the pick (#2648) and the page says so; the preview shows the saved colour.
    [Fact]
    public void Accent_PickingAReadyColour_SavesItThroughTheClient()
    {
        var cut = RenderReady();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='sab-sw-blue']")));
        cut.Find("[data-testid='sab-sw-blue']").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, _settingsClient.SetAccentCalls);
            Assert.Equal("#3d5a80", _settingsClient.LastSetAccent);
            Assert.Equal("true", cut.Find("[data-testid='sab-sw-blue']").GetAttribute("aria-checked"));
        });
    }

    [Fact]
    public void Accent_ACustomColourUnderAA_IsNeverSent()
    {
        var cut = RenderReady();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='sab-custom']")));
        cut.Find("[data-testid='sab-custom']").Change("#b5652c");

        Assert.Equal(0, _settingsClient.SetAccentCalls);
        Assert.NotNull(cut.Find("[data-testid='sab-why']"));
    }

    // D52-P6 (board SpacePage): «Профіль» is a row per field — name, logo, about — each opening its own sheet; the address stays a line below.
    private static void OpenRow(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, int index) => cut.FindAll(".ssb-prof button")[index].Click();

    private async Task PressSaveAsync(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => dock.Current!.OnSave.InvokeAsync());
    }

    // D52-P6: «Контакти і соцмережі» — one row, one sheet; the phone, Google Business and the networks are inside it.
    private static void OpenContacts(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ssb-contacts button")));
        cut.Find(".ssb-contacts button").Click();
    }

    // D52-P8: «Адреса» — one row, one sheet; the street, the clarification and the city are inside it.
    private static void OpenAddress(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=address-row]")));
        cut.Find("[data-testid=address-row]").Click();
    }

    // D52-P4 / P6 (board SpacePage): «Переглянути» is the page's one action in the dock's «Дії» column and leads to the public page of the space.
    [Fact]
    public void TheViewAction_IsRegisteredForTheDock_AndLeadsToThePublicPage()
    {
        var cut = RenderReady();
        var actions = Services.GetRequiredService<ShellActionsState>();

        cut.WaitForAssertion(() =>
        {
            var action = Assert.Single(actions.Current!.Actions);
            Assert.EndsWith("/s/demo-studio", action.Href);
        });
    }

    [Fact]
    public void ProfileRows_AreNameLogoAbout_AndTheAddressIsOneRowWithItsOwnSheet()
    {
        var cut = RenderReady();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(3, cut.FindAll(".ssb-prof button").Count);
            Assert.Contains("Studio", cut.Find(".ssb-prof").TextContent);
            Assert.Empty(cut.FindAll(".ssb-top-logo"));
            // D52-P8: the address is one row that opens a sheet — no street field sits on the page.
            Assert.Single(cut.Find(".ssb-top").QuerySelectorAll("[data-testid=address-row]"));
            Assert.Empty(cut.FindAll("input[name='street-address']"));
            // Nothing of a sheet is on the page until a row opens it.
            Assert.Empty(cut.FindAll("input[name='studio-name']"));
            Assert.Empty(cut.FindAll("textarea[name='studio-about']"));
        });
    }

    // D52-P6: the space is renamed from its sheet; only the name goes to the client (the slug, and with it `/s/…`, is not part of the call).
    [Fact]
    public async Task TheNameSheet_RenamesTheSpace_AndClosesOnSave()
    {
        var cut = RenderReady();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ssb-prof button").Count));

        OpenRow(cut, 0);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='studio-name']")));
        Assert.Equal("Studio", cut.Find("input[name='studio-name']").GetAttribute("value"));

        cut.Find("input[name='studio-name']").Change("Нова назва");
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.True(_settingsClient.RenameCalled);
            Assert.Equal("Нова назва", _settingsClient.LastRename);
            Assert.Empty(cut.FindAll("input[name='studio-name']"));
        });
    }

    [Fact]
    public void LogoAboutAddressContactsAndSocials_AreFlatRows_NotCaptionedGroups()
    {
        var cut = RenderReady();

        cut.WaitForAssertion(() =>
        {
            // Phone and Google Business are plain rows of the full-width zone, not inside a captioned group.
            Assert.Empty(cut.FindAll("[name='telephone']"));
            Assert.Empty(cut.FindAll("[name='gbp-url']"));
            Assert.Single(cut.FindAll(".ssb-contacts button"));
            Assert.Empty(cut.FindAll("textarea[name='studio-about']"));
            // D52-P7(3): the gallery is one row of the profile list, not a captioned section of its own.
            Assert.Empty(cut.FindAll(".ssb-gallery"));
            Assert.Single(cut.FindAll("[data-testid=gallery-row]"));
            Assert.Empty(cut.FindAll(".ssb-top .ssb-grp-head"));
            Assert.Empty(cut.FindAll(".ssb-rows .ssb-grp-head"));
        });
    }

    // #7160 (owner, 2026-10-07): the gallery sits under the socials; the timezone and the public-page link close the page.
    [Fact]
    public void ZonesAreInTheOrderOfTheBoard_GalleryRowUnderTheAccent_TimezoneAndPublicLinkLast()
    {
        var cut = RenderReady();

        cut.WaitForAssertion(() =>
        {
            var m = cut.Markup;
            int At(string marker) => m.IndexOf(marker, StringComparison.Ordinal);
            var order = new[] { "ssb-prof", "ssb-gallery-row", "ssb-top", "ssb-contacts", "ssb-sel ", "data-testid=\"studio-url\"" };
            var positions = order.Select(At).ToArray();
            Assert.All(positions, p => Assert.True(p >= 0, $"zone marker missing from the markup: {string.Join(", ", order.Where(o => At(o) < 0))}"));
            Assert.Equal(positions.OrderBy(p => p), positions);
        });
    }

    [Fact]
    public void AboutField_PutsTheLengthLimitInThePlaceholder()
    {
        var cut = RenderReady();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ssb-prof button").Count));
        OpenRow(cut, 2);

        cut.WaitForAssertion(() =>
        {
            var about = cut.Find("textarea[name='studio-about']");
            Assert.Contains(StudioAbout.MaxLength.ToString(), about.GetAttribute("placeholder"));
        });
    }

    [Fact]
    public void PublicPageLink_ShowsTheFullUrl_WithCopyAndOpen()
    {
        var cut = RenderReady();

        cut.WaitForAssertion(() =>
        {
            var url = cut.Find("[data-testid='studio-url']").TextContent;
            Assert.EndsWith("/s/demo-studio", url);
            Assert.Equal(url, cut.Find("a.ssb-url-open").GetAttribute("href"));
            Assert.Equal("_blank", cut.Find("a.ssb-url-open").GetAttribute("target"));
            Assert.NotNull(cut.Find("button.ssb-url-copy"));
        });
    }

    [Fact]
    public void CopyingThePublicPageUrl_WritesTheFullUrl_ToTheClipboard_AndSaysSo()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var module = JSInterop.SetupModule($"./js/social-links.js?v={FlowOS.Web.AssetVersion.Current}");
        module.Setup<bool>("copyText", _ => true).SetResult(true);

        var cut = RenderReady();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.ssb-url-copy")));

        cut.Find("button.ssb-url-copy").Click();

        cut.WaitForAssertion(() =>
        {
            var url = cut.Find("[data-testid='studio-url']").TextContent;
            // DEC-341 (#7635): the row shows the plain address, the clipboard gets it with the `link` entry-point mark.
            Assert.Contains(module.Invocations, i => i.Identifier == "copyText" && (string?)i.Arguments[0] == url + "?utm_source=link&utm_medium=flowos");
            Assert.False(string.IsNullOrWhiteSpace(cut.Find(".ssb-url-live").TextContent));
        });
    }

    // #7160 — owner: long small-print hints are removed. The «заповніть такі поля…» completeness line is gone for a
    // studio that is missing exactly the fields it used to name; the body itself rendered (the identity block is
    // the positive half, so this cannot pass on an empty page).
    [Fact]
    public void NoCompletenessBanner_EvenWhenRequiredFieldsAreMissing()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", null, null, null, null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".ssb-top"));
            Assert.Empty(cut.FindAll(".ssb-status"));
        });
    }

    [Fact]
    public void PublicPageLink_IsNotRendered_WhenTheStudioHasNoSlugYet()
    {
        _settingsClient.Slug = null;

        var cut = RenderReady();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".ssb-top"));
            Assert.Empty(cut.FindAll("[data-testid='studio-url']"));
        });
    }

    [Fact]
    public void SocialSignIn_SectionHidden_WhenNoProviderConfigured()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", null, null, null, null, "UTC", IsGoogleSignInEnabled: true, IsFacebookSignInEnabled: true);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);

        cut.WaitForAssertion(() => Assert.DoesNotContain("role=\"switch\"", cut.Markup));
    }

    [Fact]
    public void Body_RendersFlatLineFields_NoPuffyPanelsOrBoxedInputs()
    {
        var cut = RenderReady();

        cut.WaitForAssertion(() =>
        {
            // Flat/line canon: tonal-hairline groups + FlowLineField line-rows.
            Assert.Contains("ssb-prof-row", cut.Markup);
            // No .flow-panel cards, no legacy boxed form scaffolding.
            Assert.DoesNotContain("flow-panel", cut.Markup);
            Assert.DoesNotContain("flow-form-actions", cut.Markup);
            Assert.DoesNotContain("flow-inline-message", cut.Markup);
        });

        // The line-fields are the sheets' — the address one is opened here.
        OpenAddress(cut);
        cut.WaitForAssertion(() => Assert.Contains("lf-input", cut.Markup));
    }

    [Fact]
    public void Timezone_RendersCustomCanonMenu_NotNativeSelect()
    {
        var cut = RenderReady();

        cut.WaitForAssertion(() =>
        {
            // The timezone control is a line trigger, never a native <select>/<option>.
            Assert.Contains("ssb-sel-value", cut.Markup);
            Assert.DoesNotContain("<select", cut.Markup);
            Assert.DoesNotContain("<option", cut.Markup);
        });

        // Opening the trigger reveals a floating menu of canon-styled line-row items.
        cut.Find(".ssb-sel-value").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("ssb-menu", cut.Markup);
            Assert.Contains("ssb-opt", cut.Markup);
        });
    }

    // #7060 — the welcomed-disciplines editor lives only in its own category now; this body must not be a
    // second editor of the same data, and must not write the set as a side effect of any other row.
    [Fact]
    public async Task Disciplines_AreNotEditedOnTheSpaceProfile()
    {
        var cut = RenderReady();

        cut.WaitForAssertion(() =>
        {
            // The control: the body rendered, so the absences below are about the group, not the page.
            Assert.NotEmpty(cut.FindAll("[data-testid=address-row]"));
            Assert.Empty(cut.FindAll(".dms-trigger"));
            Assert.DoesNotContain("type=\"checkbox\"", cut.Markup);
        });

        OpenContacts(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input")));
        cut.Find("input[name=telephone]").Change("+380 44 000 0000");
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() => Assert.True(_settingsClient.UpdateCalled));
        Assert.False(_settingsClient.DisciplinesSetCalled);
    }

    // #7060 / page-canon §5b rule 2 — no help caption under a field. A section caption is the only
    // `.ssb-grp-sub` this body could still render, and none of its populated groups should.
    [Fact]
    public void Body_CarriesNoHelpCaptionsUnderItsFields()
    {
        var cut = RenderReady();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll("[data-testid=address-row]"));
            Assert.Empty(cut.FindAll(".ssb-grp-sub"));
        });
    }

    [Fact]
    // #2648 — THESE TWO TESTS PINNED THE RETIRED DOCK.
    //
    // They asserted that the body registers a dock context and that pressing its «Зберегти» persists
    // everything at once. Both were true, and both were the bug: the ratified settings design (#2132)
    // has NO dock — settings is a ring of inline-saving line-rows, and every other body on this page
    // already behaved that way. A test that demands the dock exist would have defended it forever.
    //
    // What they were really guarding survives, and is asserted below: the writes reach the client, and
    // a rejection lands inline next to the field that caused it rather than as a banner.
    public async Task NoDock_IsRegisteredAtAll_SettingsHasNone()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", "1 St", "Kyiv", "123", null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.Markup));

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.False(dock.ContextActive);
        Assert.Null(dock.Current);

        await Task.CompletedTask;
    }

    [Fact]
    public async Task EditingAField_SavesItself_WithNoSaveToPress()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", "1 St", "Kyiv", "123", null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);
        OpenContacts(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=telephone]")));

        cut.Find("input[name=telephone]").Change("+380 44 000 0000");
        await PressSaveAsync(cut);

        // The row committed on the change that left it. Nothing was pressed, and nothing was lost.
        cut.WaitForAssertion(() => Assert.True(_settingsClient.UpdateCalled));
    }

    // #5447 — the About row. It is on the same inline-saving tab as the fields above, so it must commit
    // on the change that leaves it: a studio that typed a paragraph and walked away must not lose it.
    // Asserted through the client rather than through the textarea's own value, because a two-way bind
    // updates the field while saving nothing — which is exactly the shape this test was written against.
    [Fact]
    public async Task EditingTheAbout_SavesFromItsSheet_AndReachesTheClient()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", "1 St", "Kyiv", "123", null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ssb-prof button").Count));
        OpenRow(cut, 2);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("textarea[name=studio-about]")));

        cut.Find("textarea[name=studio-about]").Change("Простір для щоденної практики.");
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.True(_settingsClient.SetAboutCalled);
            Assert.Equal("Простір для щоденної практики.", _settingsClient.LastSetAbout);
        });
    }

    // Emptying the field clears it rather than storing "" — the public page renders no region for null,
    // and a blank string reaching the client would be a second way to say the same thing.
    [Fact]
    public async Task ClearingTheAbout_SendsNullNotBlank()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", "1 St", "Kyiv", "123", null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false,
            About: "Простір для щоденної практики.");
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ssb-prof button").Count));
        OpenRow(cut, 2);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("textarea[name=studio-about]")));

        cut.Find("textarea[name=studio-about]").Change("   ");
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.True(_settingsClient.SetAboutCalled);
            Assert.Null(_settingsClient.LastSetAbout);
        });
    }

    // #2943 — auto-save legibility. A row that saves itself with no acknowledgement read as «nothing
    // saved» (owner reported it on staging). A successful commit now shows a quiet «Збережено» via the
    // shared flow-inline-message-success affordance — without reintroducing a «Зберегти» submit dock.
    [Fact]
    public async Task EditingAValidField_ShowsSavedConfirmation_WithoutASubmitDock()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", "1 St", "Kyiv", "123", null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);
        OpenContacts(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=telephone]")));

        cut.Find("input[name=telephone]").Change("+380 44 000 0000");
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("flow-inline-message-success", cut.Markup);
            // No return of a submit dock, and the success is not rendered as an error.
            Assert.DoesNotContain("ssb-msg--save", cut.Markup);
            Assert.DoesNotContain("flow-page-empty", cut.Markup);
        });
    }

    // #7051 — the studio's «Соцмережі» is the shared SocialLinks editor: a handle typed into an opened key reaches the
    // client as the canonical URL, one network at a time.
    [Fact]
    public async Task SocialLink_TypedAsAHandle_ReachesTheClientAsTheCanonicalUrl()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", "1 St", "Kyiv", "123", null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);
        OpenContacts(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sl-key")));

        cut.FindAll(".sl-key")[(int)SocialNetwork.Instagram].Click();
        cut.Find("input[name='studio-social-instagram']").Change("@maria");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(SocialNetwork.Instagram, _settingsClient.LastSetSocialNetwork);
            Assert.Equal("https://instagram.com/maria", _settingsClient.LastSetSocialValue);
        });
    }

    // A value SocialLinks let through can still be refused at the write; the row goes back to what is stored and
    // the page stays up (the #2453 class) with the group's own error line.
    [Fact]
    public async Task SocialLink_RefusedAtTheWrite_RevertsTheRow_AndKeepsThePageUp()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", "1 St", "Kyiv", "123", null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false);
        _settingsClient.SetSocialLinkThrows = "tenant.social_link_invalid";
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);
        OpenContacts(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sl-key")));

        cut.FindAll(".sl-key")[(int)SocialNetwork.Instagram].Click();
        cut.Find("input[name='studio-social-instagram']").Change("@maria");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("ssb-msg--save", cut.Markup);
            Assert.DoesNotContain("flow-page-empty", cut.Markup);
            Assert.Empty(cut.FindAll(".sl-key--set"));
        });
    }

    // #2648 — THE CRASH NO TEST COULD SEE, found by typing a bad phone number into the live app.
    //
    // `Tenant.UpdateStudioSettings` throws `tenant.invalid_telephone`, and this body caught exactly two
    // codes: the GBP url and the timezone. So a phone number the domain refuses did not raise an error —
    // it took the Blazor circuit down (the #2453 class), and there was not even a resource string to show
    // if anyone had caught it. Green suite, green build, dead page.
    [Fact]
    public async Task InvalidTelephone_ShowsInlineFieldError_AndDoesNotKillTheCircuit()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", "1 St", "Kyiv", "123", null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false);
        _settingsClient.UpdateThrows = "tenant.invalid_telephone";
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);
        OpenContacts(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=telephone]")));

        cut.Find("input[name=telephone]").Change("not-a-phone");
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("ssb-field--err", cut.Markup);
            Assert.Contains("ssb-msg", cut.Markup);
            // The ErrorBoundary fallback — if this renders, the rejection escaped and the page is gone.
            Assert.DoesNotContain("flow-page-empty", cut.Markup);
        });
    }

    // A rejection this surface cannot name is still a rejection. It must be said, not crashed on.
    [Fact]
    public async Task UnknownDomainRejection_ShowsAMessage_RatherThanKillingTheCircuit()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", "1 St", "Kyiv", "123", null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false);
        _settingsClient.UpdateThrows = "tenant.some_future_rule";
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);
        OpenContacts(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=telephone]")));

        cut.Find("input[name=telephone]").Change("+380 44 000 0000");
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("ssb-msg--save", cut.Markup);
            Assert.DoesNotContain("flow-page-empty", cut.Markup);
        });
    }

    [Fact]
    public async Task InvalidGbpUrl_ShowsInlineFieldError_NotTopBanner()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", null, null, null, "bad", "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false);
        _settingsClient.UpdateThrows = "tenant.invalid_gbp_url";
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);
        OpenContacts(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=gbp-url]")));

        cut.Find("input[name=gbp-url]").Change("still not a link");
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            // Per-field inline validation (§4a), not a top-of-form banner.
            Assert.Contains("ssb-field--err", cut.Markup);
            Assert.Contains("ssb-msg", cut.Markup);
            Assert.DoesNotContain("flow-inline-message", cut.Markup);
        });
    }

    // ── The address sheet (#3519, #7060, D52-P8) ─────────────────────────────────────────────
    //
    // The behaviour under test is not "a menu appears" but WHICH DATA A SAVE COMMITS — street, city, the clarification and the pin as ONE
    // ChangeAddressAsync — and, the half that is easy to leave untested, that the free-text path is untouched. A suggestion or a pin only
    // FILLS the sheet; nothing is written until «Зберегти».

    // #3529 re-pointed this: the default provider is keyless Photon, so an empty config no longer means "off"; the claim that still holds belongs to the
    // Google provider — selecting it without a key leaves the menu off rather than half-configured.
    [Fact]
    public async Task AddressSuggestions_AreNotOffered_WhenGoogleIsSelectedWithoutAKey()
    {
        var sheet = OpenAddressSheet(
            new StudioSettingsDto("Studio", "1 St", "Kyiv", null, null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false),
            provider: "google",
            mapsKey: "");

        await sheet.InvokeAsync(() => sheet.Instance.OnSuggestions([new SpaceAddressSheet.PlaceSuggestion("x-0", "вул. Тестова, 1", "Київ")]));

        // The control: the field renders, so the absences below are about the menu, not the sheet.
        Assert.NotEmpty(sheet.FindAll("input[name=street-address]"));
        Assert.Empty(sheet.FindAll(".sas-opt"));
        Assert.DoesNotContain("sas-attr", sheet.Markup);
    }

    [Fact]
    public async Task SelectingASuggestion_FillsTheSheet_AndSaveWritesAddressAndCoordinatesInOneCommand()
    {
        var cut = OpenAddressPage(resolved: new SpaceAddressSheet.ResolvedPlace("вул. Тестова, 1", "Київ", 50.4738, 30.4901));
        var sheet = cut.FindComponent<SpaceAddressSheet>();

        // Through the renderer's dispatcher — this is what the JS module's callback does at runtime.
        await sheet.InvokeAsync(() => sheet.Instance.OnSuggestions([new SpaceAddressSheet.PlaceSuggestion("place-1", "вул. Тестова, 1", "Київ, Україна")]));

        sheet.WaitForAssertion(() => Assert.NotEmpty(sheet.FindAll(".sas-opt")));
        // The credit rides with the predictions, not with the map.
        Assert.Contains("sas-attr", sheet.Markup);

        sheet.Find(".sas-opt").Click();

        sheet.WaitForAssertion(() => Assert.Empty(sheet.FindAll(".sas-opt")));
        // A pick fills the fields and writes nothing yet.
        Assert.Empty(_settingsClient.AddressChanges);

        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            var change = Assert.Single(_settingsClient.AddressChanges);
            Assert.Equal(("вул. Тестова, 1", "Київ", null, 50.4738, 30.4901), change);
        });
    }

    [Fact]
    public async Task FreeTextAddress_SavesTheText_AndCapturesNoCoordinates()
    {
        var cut = OpenAddressPage();

        cut.Find("input[name=street-address]").Change("вулиця якої Google не знає 5");
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            var change = Assert.Single(_settingsClient.AddressChanges);
            Assert.Equal("вулиця якої Google не знає 5", change.Street);
            // Coordinates are left null rather than guessed (#3519 AC) — the save is NOT blocked.
            Assert.Null(change.Lat);
            Assert.Null(change.Lng);
        });
    }

    // Stale coordinates are worse than none: they place the map and near-me search at an address the studio has stopped claiming.
    [Fact]
    public async Task EditingAChosenStreetByHand_ClearsItsCoordinates()
    {
        var cut = OpenAddressPage(settings: new StudioSettingsDto(
            "Studio", "вул. Тестова, 1", "Київ", null, null, "UTC",
            IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false,
            Latitude: 50.4738, Longitude: 30.4901));

        cut.Find("input[name=street-address]").Change("вул. Тестова, 2");
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            var change = Assert.Single(_settingsClient.AddressChanges);
            Assert.Equal("вул. Тестова, 2", change.Street);
            Assert.Equal("Київ", change.City);
            Assert.Null(change.Lat);
            Assert.Null(change.Lng);
        });
    }

    // The board's three fields, filled from the stored address: «Вулиця і будинок», «Уточнення», «Місто» — no single composed line any more.
    [Fact]
    public void TheSheet_ShowsStreetClarificationAndCity_AsThreeFields()
    {
        var cut = OpenAddressPage(settings: new StudioSettingsDto(
            "Studio", "вул. Сагайдачного, 12", "Київ, Поділ", null, null, "UTC",
            IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false,
            AddressNote: "2 поверх"));

        Assert.Equal("вул. Сагайдачного, 12", cut.Find("input[name=street-address]").GetAttribute("value"));
        Assert.Equal("2 поверх", cut.Find("input[name=address-note]").GetAttribute("value"));
        Assert.Equal("Київ, Поділ", cut.Find("input[name=address-locality]").GetAttribute("value"));
        // The clarification is held to the length the domain accepts, so the refusal cannot be reached from here.
        Assert.Equal(Tenant.MaxAddressNoteLength.ToString(), cut.Find("input[name=address-note]").GetAttribute("maxlength"));
    }

    // #10213, D52-C13: «Район ›» opens the fixed list of the city the address names; the pick is staged and written after the address.
    [Fact]
    public async Task PickingADistrict_WritesTheAddressThenTheDistrict()
    {
        var cut = OpenAddressPage(settings: new StudioSettingsDto(
            "Studio", "вул. Юрківська, 28", "Київ", null, null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false));

        cut.Find("[data-testid=address-district]").Click();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sas-district").Count));
        Assert.Equal(["podil", "tsentr"], cut.FindAll(".sas-district").Select(d => d.GetAttribute("data-district")));  // by the alphabet, not the table's order (#13966)
        cut.Find("[data-district=podil]").Click();
        await PressSaveAsync(cut);
        cut.WaitForAssertion(() => Assert.Contains("Поділ", cut.Find("[data-testid=address-district]").TextContent));

        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("podil", Assert.Single(_settingsClient.DistrictChanges));
            Assert.Single(_settingsClient.AddressChanges);
        });
    }

    [Fact]
    public void ACityWithNoList_OffersNoDistrictRow()
    {
        var cut = OpenAddressPage(settings: new StudioSettingsDto(
            "Studio", "вул. Сагайдачного, 1", "Львів", null, null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false));

        Assert.Empty(cut.FindAll("[data-testid=address-district]"));
    }

    [Fact]
    public async Task ChangingTheCity_ClearsADistrictThatIsNotOnTheNewCitysList()
    {
        var cut = OpenAddressPage(settings: new StudioSettingsDto(
            "Studio", "вул. Юрківська, 28", "Київ", null, null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false,
            AddressDistrict: "podil"));
        Assert.Contains("Поділ", cut.Find("[data-testid=address-district]").TextContent);

        cut.Find("input[name=address-locality]").Change("Львів");
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() => Assert.Null(Assert.Single(_settingsClient.DistrictChanges)));
    }

    // The row shows «street · clarification», as the board draws it; the city lives in the sheet.
    [Fact]
    public void TheRow_ShowsStreetThenTheClarification()
    {
        var cut = RenderStudioPage(new StudioSettingsDto(
            "Studio", "вул. Сагайдачного, 12", "Київ", null, null, "UTC",
            IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false,
            AddressNote: "2 поверх"));

        cut.WaitForAssertion(() => Assert.Equal("вул. Сагайдачного, 12 · 2 поверх", cut.Find("[data-testid=address-row] .ssb-prof-sub").TextContent.Trim()));
    }

    // ONE value, ONE command: street, city, clarification and pin travel together, so there is no state of a new street over an old clarification.
    [Fact]
    public async Task Save_WritesStreetCityAndClarification_InOneCommand()
    {
        var cut = OpenAddressPage();

        cut.Find("input[name=street-address]").Change("вул. Сумська, 12");
        cut.Find("input[name=address-note]").Change("  двір, 2 поверх ");
        cut.Find("input[name=address-locality]").Change("Харків");
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            var change = Assert.Single(_settingsClient.AddressChanges);
            Assert.Equal(("вул. Сумська, 12", "Харків", "двір, 2 поверх", (double?)null, (double?)null), change);
            // The sheet closes on a save.
            Assert.Empty(cut.FindAll("input[name=street-address]"));
        });
        Assert.False(_settingsClient.UpdateCalled);
    }

    // Boards DeskSpaceEdit*: from 1024px a sheet is a side panel that lies over the page's own foot, so it draws the keys itself — the same two keys the phone's dock
    // carries — and the contextual dock steps aside on a desktop (HiddenOnDesktop).
    [Fact]
    public void TheSheet_DrawsItsOwnFootKeys_ForTheSidePanel_AndTheDockStepsAsideOnADesktop()
    {
        var cut = OpenAddressPage();
        var dock = Services.GetRequiredService<ShellDockState>();

        Assert.True(dock.Current!.HiddenOnDesktop);
        var keys = cut.FindAll(".sfs-foot .ar-key");
        Assert.Equal(2, keys.Count);
        Assert.Equal(["Cancel", "Save"], keys.Select(k => k.GetAttribute("aria-label")!).ToArray());
    }

    [Fact]
    public void Save_IsDead_UntilSomethingChanged()
    {
        var cut = OpenAddressPage();
        var dock = Services.GetRequiredService<ShellDockState>();

        Assert.False(dock.Current!.Keys!.Single(k => k.Kind == DockKeyKind.Primary).Enabled);

        cut.Find("input[name=address-note]").Change("2 поверх");

        cut.WaitForAssertion(() => Assert.True(dock.Current!.Keys!.Single(k => k.Kind == DockKeyKind.Primary).Enabled));
    }

    [Fact]
    public async Task BlankingTheStreet_ClearsTheCityAndTheCoordinates()
    {
        var cut = OpenAddressPage(settings: new StudioSettingsDto(
            "Studio", "вул. Тестова, 1", "Київ", null, null, "UTC",
            IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false,
            Latitude: 50.4738, Longitude: 30.4901));

        cut.Find("input[name=street-address]").Change("");
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            var change = Assert.Single(_settingsClient.AddressChanges);
            Assert.Null(change.Street);
            Assert.Null(change.City);
            Assert.Null(change.Lat);
        });
    }

    // ── The map pin (#7060) — an accelerator, never a gate ───────────────────────────────────────

    private static Task PickOnMap(IRenderedComponent<SpaceAddressSheet> sheet, double lat, double lng)
    {
        var picker = sheet.FindComponent<AddressMapPicker>();
        return sheet.InvokeAsync(() => picker.Instance.ValueChanged.InvokeAsync(GeoCoordinates.Create(lat, lng)));
    }

    // D52-D1 (#10828, board DeskAddressStep): from 1024 px the pin is a STEP of the address panel — «‹ Address» on top, the street field gone while the map is up and back, with what was typed, when the step ends.
    [Fact]
    public void AtADesk_TheMapPin_ReplacesThePanelsContent_AndBackBringsTheTypedStreetBack()
    {
        var cut = OpenAddressPage();
        JSInterop.SetupModule($"./js/viewport.js?v={FlowOS.Web.AssetVersion.Current}").Setup<bool>("isAtLeast", 1024).SetResult(true);
        cut.Find("input[name=street-address]").Change("вул. Тестова, 1");

        cut.Find(".lf-trailing .amp-trigger--icon").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".psc")));
        Assert.Empty(cut.FindAll("input[name=street-address]"));
        Assert.Empty(cut.FindAll(".sfs"));
        Assert.Single(cut.FindAll(".fsh-sheet"));
        Assert.Equal("вул. Тестова, 1", cut.Find(".ams-addr").TextContent.Trim());
        Assert.NotEmpty(cut.Find("button.psc-up").TextContent.Trim());

        cut.Find("button.psc-up").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=street-address]")));
        Assert.Empty(cut.FindAll(".psc"));
        Assert.Equal("вул. Тестова, 1", cut.Find("input[name=street-address]").GetAttribute("value"));
        // Nothing was written by a step that picked nothing.
        Assert.Empty(_settingsClient.AddressChanges);
    }

    // The street suggestions are bound to the street field's element. A step takes that element out of the page and brings a NEW one back, so the handle is disposed and started again on it — once,
    // not on every render; a step that never took the field out (the sheet over it, below the desk) leaves the handle alone. Counted against what the page itself started (the page has other suggestion fields).
    private (int Started, int Disposed) SuggestionCalls() =>
        (_suggestionModule!.Invocations["start"].Count(), _suggestionModule!.Invocations["dispose"].Count());

    [Fact]
    public void TheStreetSuggestions_AreStartedAgainOnTheNewElement_AfterAMapStep()
    {
        var cut = OpenAddressPage();
        JSInterop.SetupModule($"./js/viewport.js?v={FlowOS.Web.AssetVersion.Current}").Setup<bool>("isAtLeast", 1024).SetResult(true);
        cut.WaitForAssertion(() => Assert.True(SuggestionCalls().Started >= 1));
        var before = SuggestionCalls();

        cut.Find(".lf-trailing .amp-trigger--icon").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".psc")));
        cut.Find("button.psc-up").Click();

        // Two pairs: the street's handle, restarted by the sheet on the new element, and the city field's, a component the step drops and the return builds again (it starts as it did the first time).
        cut.WaitForAssertion(() => Assert.Equal((before.Started + 2, before.Disposed + 2), SuggestionCalls()));

        // Settled: further renders of the sheet start nothing more.
        cut.Find("input[name=street-address]").Change("вул. Тестова, 1");
        Assert.Equal((before.Started + 2, before.Disposed + 2), SuggestionCalls());
    }

    [Fact]
    public void TheStreetSuggestions_AreLeftAloneBelowTheDesk_WhereTheMapIsTheSheetOverThePage()
    {
        var cut = OpenAddressPage();
        JSInterop.SetupModule($"./js/viewport.js?v={FlowOS.Web.AssetVersion.Current}").Setup<bool>("isAtLeast", 1024).SetResult(false);
        cut.WaitForAssertion(() => Assert.True(SuggestionCalls().Started >= 1));
        var before = SuggestionCalls();

        cut.Find(".lf-trailing .amp-trigger--icon").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fsh-sheet .psc")));
        cut.Find(".psc-foot button.ar-key[aria-label='Back']").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fsh-sheet .psc")));
        Assert.Equal(before, SuggestionCalls());
    }

    // The negative half: below the panel's line the address sheet keeps its fields and the map is the sheet over it.
    [Fact]
    public void BelowTheDesk_TheMapPin_OpensTheSheetOverTheAddressSheet()
    {
        var cut = OpenAddressPage();
        JSInterop.SetupModule($"./js/viewport.js?v={FlowOS.Web.AssetVersion.Current}").Setup<bool>("isAtLeast", 1024).SetResult(false);

        cut.Find(".lf-trailing .amp-trigger--icon").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fsh-sheet .psc")));
        Assert.NotEmpty(cut.FindAll("input[name=street-address]"));
    }

    [Fact]
    public void TheStreetField_OffersTheMapPin_AsATrailingIcon()
    {
        var cut = OpenAddressPage();

        Assert.NotEmpty(cut.FindAll(".lf-trailing .amp-trigger--icon"));
    }

    [Fact]
    public async Task PickingAPoint_OnAnEmptyStreet_ProposesTheAddress_AndKeepsTheCoordinates()
    {
        Services.AddSingleton(PhotonAnswering(
            """{"features":[{"geometry":{"type":"Point","coordinates":[30.5,50.45]},"properties":{"street":"Тестова вулиця","housenumber":"1","city":"Київ"}}]}"""));
        var cut = OpenAddressPage();
        var sheet = cut.FindComponent<SpaceAddressSheet>();

        await PickOnMap(sheet, 50.45, 30.5);
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            var change = Assert.Single(_settingsClient.AddressChanges);
            Assert.Equal("Тестова вулиця, 1", change.Street);
            Assert.Equal("Київ", change.City);
            Assert.Equal(50.45, change.Lat);
            Assert.Equal(30.5, change.Lng);
        });
    }

    // What the owner typed is never overwritten by a pick — the pin then simply pins that text.
    [Fact]
    public async Task PickingAPoint_OverTypedText_KeepsTheText_AndStoresTheCoordinates()
    {
        Services.AddSingleton(PhotonAnswering(
            """{"features":[{"geometry":{"type":"Point","coordinates":[30.5,50.45]},"properties":{"street":"Інша вулиця","housenumber":"9","city":"Львів"}}]}"""));
        var cut = OpenAddressPage(settings: new StudioSettingsDto(
            "Studio", "вул. Моя, 3", "Київ", null, null, "UTC",
            IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false));
        var sheet = cut.FindComponent<SpaceAddressSheet>();

        await PickOnMap(sheet, 50.45, 30.5);
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            var change = Assert.Single(_settingsClient.AddressChanges);
            Assert.Equal("вул. Моя, 3", change.Street);
            Assert.Equal("Київ", change.City);
            Assert.Equal(50.45, change.Lat);
        });
    }

    // INV-TEN-005: coordinates without a street are refused by the domain, so a point with no resolvable and no typed street is not kept — and the owner
    // is told what completes it.
    [Fact]
    public async Task PickingAPoint_WithNoStreetAvailable_KeepsNothing_AndSaysWhatCompletesIt()
    {
        var cut = OpenAddressPage();
        var sheet = cut.FindComponent<SpaceAddressSheet>();

        await PickOnMap(sheet, 50.45, 30.5);

        sheet.WaitForAssertion(() => Assert.NotEmpty(sheet.FindAll(".sas-msg--note")));
        // Nothing changed, so there is nothing to save.
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.False(dock.Current!.Keys!.Single(k => k.Kind == DockKeyKind.Primary).Enabled);
        Assert.Empty(_settingsClient.AddressChanges);
    }

    private static FlowOS.Web.Geo.PhotonGeoSuggestionProvider PhotonAnswering(string json) =>
        new(new HttpClient(new CannedGeoHandler(json)),
            new FlowOS.Web.Geo.GeoSuggestionCache(),
            new ConfigurationBuilder().Build(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<FlowOS.Web.Geo.PhotonGeoSuggestionProvider>.Instance);

    private sealed class CannedGeoHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(json) });
    }

    // AC: a tenant that has an address but no coordinates (every row that predates #3519) must still
    // load and save. Pre-existing rows are not backfilled here — that is #3520's concern.
    [Fact]
    public async Task TenantWithAddressButNoCoordinates_LoadsAndSaves()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", "1 St", "Kyiv", null, null, "UTC",
            IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);
        OpenContacts(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=telephone]")));

        cut.Find("input[name=telephone]").Change("+380 44 000 0000");
        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.True(_settingsClient.UpdateCalled);
            Assert.Equal("1 St", _settingsClient.LastStreetAddress);
            Assert.Null(_settingsClient.LastLatitude);
            Assert.DoesNotContain("flow-page-empty", cut.Markup);
        });
    }

    // #3529 — the provider decides which JS module is imported and which credit is rendered; everything the tests below assert about BEHAVIOUR is
    // provider-independent by design, which is the point of the seam. Photon is the default, so it is the default here too.
    private BunitJSModuleInterop? _suggestionModule;

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> OpenAddressPage(
        StudioSettingsDto? settings = null,
        SpaceAddressSheet.ResolvedPlace? resolved = null,
        string provider = "photon",
        string mapsKey = "test-key")
    {
        _settingsClient.Settings = settings ?? new StudioSettingsDto(
            "Studio", null, null, null, null, "UTC",
            IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GoogleMaps:BrowserApiKey"] = mapsKey,
                ["Geo:SuggestionProvider"] = provider,
            })
            .Build());

        // Loose mode covers the module's fire-and-forget calls (start / setInputValue / dispose); the one call whose RESULT drives behaviour is planned explicitly.
        JSInterop.Mode = JSRuntimeMode.Loose;
        // #3537 — the default path's module is geo-suggest.js, which calls OUR /geo/suggest endpoint instead of a third-party geocoder.
        var module = JSInterop.SetupModule(provider == "google" ? "./js/places-autocomplete.js" : "./js/geo-suggest.js");
        _suggestionModule = module;
        // A sheet that opens after the page (the map step's own sheet below the desk) imports these two; Loose answers their attach/detach instead of leaving a planned call without a result.
        foreach (var sheetModule in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{sheetModule}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
        // #3886 — resolve() lives on the per-instance HANDLE `start()` returns; bUnit's Loose mode auto-answers an unconfigured
        // InvokeAsync<IJSObjectReference> with a working loose-mode reference whose invocations route through this SAME module's Setups.
        module.Setup<SpaceAddressSheet.ResolvedPlace?>("resolve", _ => true).SetResult(resolved ?? new SpaceAddressSheet.ResolvedPlace(null, null, null, null));

        var cut = RenderStudioSettingsPage(Guid.NewGuid());
        OpenAddress(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=street-address]")));
        return cut;
    }

    private IRenderedComponent<SpaceAddressSheet> OpenAddressSheet(
        StudioSettingsDto settings,
        string provider = "photon",
        string mapsKey = "test-key")
        => OpenAddressPage(settings, provider: provider, mapsKey: mapsKey).FindComponent<SpaceAddressSheet>();

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderStudioPage(StudioSettingsDto settings)
    {
        _settingsClient.Settings = settings;
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        return RenderStudioSettingsPage(Guid.NewGuid());
    }

    // #3583 — THERE IS DELIBERATELY NO bUnit TEST HERE, and that is a finding rather than an omission.
    //
    // The defect is a re-entrancy race: `_placesModule` is assigned only after the awaited `import`, and Blazor does not wait for an incomplete
    // OnAfterRenderAsync before rendering again, so a second pass arriving mid-import started the module twice and attached two input listeners to one
    // element. A test asserting "start is invoked once across re-renders" was written, and it PASSED WITH THE FIX REVERTED — bUnit's JSInterop completes
    // the import synchronously, so the window the bug lives in never opens in the test renderer. The evidence is the live before/after instead
    // (one dispatched input event on street-address produced 2 requests to /geo/suggest before and 1 after, measured over CDP).

    // ── Provider switch (#3529) ──────────────────────────────────────────────────
    //
    // The credit is the licence term, not decoration: showing Google's on OpenStreetMap data (or the reverse) misstates where the data came from.
    // So each provider's credit is asserted BOTH ways — that the right one appears and that the other does not.

    [Fact]
    public async Task DefaultProvider_IsKeylessPhoton_AndCreditsOpenStreetMap()
    {
        var sheet = OpenAddressPage(resolved: new SpaceAddressSheet.ResolvedPlace("вул. Тестова, 1", "Київ", 50.45, 30.52)).FindComponent<SpaceAddressSheet>();

        await sheet.InvokeAsync(() => sheet.Instance.OnSuggestions([new SpaceAddressSheet.PlaceSuggestion("photon-0", "вул. Тестова, 1", "Київ, Україна")]));

        sheet.WaitForAssertion(() =>
        {
            Assert.NotEmpty(sheet.FindAll(".sas-opt"));
            Assert.Contains("OpenStreetMap", sheet.Markup);
            Assert.DoesNotContain("Powered by Google", sheet.Markup);
        });
    }

    [Fact]
    public async Task GoogleProvider_CreditsGoogle_NotOpenStreetMap()
    {
        var sheet = OpenAddressPage(
            resolved: new SpaceAddressSheet.ResolvedPlace("вул. Тестова, 1", "Київ", 50.45, 30.52),
            provider: "google").FindComponent<SpaceAddressSheet>();

        await sheet.InvokeAsync(() => sheet.Instance.OnSuggestions([new SpaceAddressSheet.PlaceSuggestion("place-1", "вул. Тестова, 1", "Київ, Україна")]));

        sheet.WaitForAssertion(() =>
        {
            Assert.Contains("Powered by Google", sheet.Markup);
            Assert.DoesNotContain("OpenStreetMap", sheet.Markup);
        });
    }

    // A typo in the provider name must switch the menu OFF, never fall back to a service nobody named — otherwise a misconfiguration silently sends
    // every keystroke to a third party. Loose interop ON PURPOSE: under strict mode this would pass because the module import throws, i.e. for a reason
    // that has nothing to do with the switch.
    [Fact]
    public async Task UnrecognisedProvider_DisablesSuggestions_RatherThanFallingBack()
    {
        var sheet = OpenAddressPage(provider: "typo").FindComponent<SpaceAddressSheet>();

        // Force-feed suggestions past the disabled provider: even so, no menu may render.
        await sheet.InvokeAsync(() => sheet.Instance.OnSuggestions([new SpaceAddressSheet.PlaceSuggestion("x-0", "вул. Тестова, 1", "Київ")]));

        sheet.WaitForAssertion(() =>
        {
            Assert.NotEmpty(sheet.FindAll("input[name=street-address]"));
            Assert.Empty(sheet.FindAll(".sas-opt"));
            Assert.DoesNotContain("sas-attr", sheet.Markup);
        });
    }

    // #10258 (G4), board SpaceEditSocialGoogle: the row «Взяти з Google» sits above the phone in the contacts sheet — only with the release flag on AND a connected profile.
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void ContactsSheet_ShowsTheGoogleTakeRow_OnlyWhenTheFlagIsOnAndTheProfileConnected(bool flagOn, bool connected, bool expectedRow)
    {
        var import = NSubstitute.Substitute.For<IGoogleBusinessImportClient>();
        NSubstitute.SubstituteExtensions.Returns(import.IsConnectedAsync(NSubstitute.Arg.Any<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId>(), NSubstitute.Arg.Any<CancellationToken>()), connected);
        Services.AddSingleton(import);
        if (flagOn)
            Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
                new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.IntegrationsGoogleBusinessProfile));

        var cut = RenderReady();
        OpenContacts(cut);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=telephone]")));
        Assert.Equal(expectedRow, cut.FindAll("[name=google-business-take]").Count == 1);
        if (expectedRow)
            Assert.Equal("/settings?active=integrations&import=google-business", cut.Find("[name=google-business-take]").GetAttribute("href"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderReady()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", "1 St", "Kyiv", "123", null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        return RenderStudioSettingsPage(tenantId);
    }

    // #3534 — an unrecognised Geo:SuggestionProvider disables the address menu, correctly and invisibly:
    // the owner sees a plain, working line-field either way, so a typo is indistinguishable from a
    // deliberate switch-off. The log line is the whole diagnosis, and it must name the value that was read.
    //
    // The value is unique per run because the warning is deduped per distinct value process-wide — a
    // fixed literal would pass or fail depending on which test ran first, which is the kind of order
    // dependence that makes a suite lie once rather than fail once.
    [Fact]
    public void UnrecognisedSuggestionProvider_LogsOnce_NamingTheValueItRead()
    {
        var typo = "photonn-" + Guid.NewGuid().ToString("N")[..8];
        var log = ConfigureSuggestionProvider(typo);

        OpenAddress(RenderStudioSettingsPage(Guid.NewGuid()));

        var warning = Assert.Single(log.Warnings, w => w.Contains("Geo:SuggestionProvider", StringComparison.Ordinal));
        Assert.Contains(typo, warning, StringComparison.Ordinal);

        // "Once" is the claim, so a second owner opening «Студія» must add nothing — otherwise the line
        // repeats per circuit and buries the log it exists to keep readable.
        OpenAddress(RenderStudioSettingsPage(Guid.NewGuid()));

        Assert.Single(log.Warnings, w => w.Contains("Geo:SuggestionProvider", StringComparison.Ordinal));
    }

    // The control. Without it the assertion above passes for a component that warns about EVERY provider,
    // or for a capture that never received anything — and a warning on the default path would be noise on
    // every healthy install.
    [Theory]
    [InlineData("photon")]
    [InlineData("google")]
    public void RecognisedSuggestionProvider_LogsNothing(string provider)
    {
        var log = ConfigureSuggestionProvider(provider);

        OpenAddress(RenderStudioSettingsPage(Guid.NewGuid()));

        Assert.DoesNotContain(log.Warnings, w => w.Contains("Geo:SuggestionProvider", StringComparison.Ordinal));
    }

    // Registration only — bUnit refuses new services once anything has been resolved, so rendering lives
    // in the test and this runs exactly once per context.
    private CapturingLoggerProvider ConfigureSuggestionProvider(string provider)
    {
        var capture = new CapturingLoggerProvider();
        Services.AddLogging(b => b.AddProvider(capture));
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Geo:SuggestionProvider"] = provider,
                ["GoogleMaps:BrowserApiKey"] = "test-key",
            })
            .Build());
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", null, null, null, null, "UTC",
            IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false);
        JSInterop.Mode = JSRuntimeMode.Loose;

        return capture;
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly List<string> _warnings = [];

        public IReadOnlyList<string> Warnings
        {
            get { lock (_warnings) return _warnings.ToList(); }
        }

        public ILogger CreateLogger(string categoryName) => new Capturing(this);

        public void Dispose() { }

        private sealed class Capturing(CapturingLoggerProvider owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (logLevel < LogLevel.Warning) return;
                lock (owner._warnings) owner._warnings.Add(formatter(state, exception));
            }
        }
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderStudioSettingsPage(Guid tenantId)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", tenantId.ToString()),
            new Claim("platform_actor_id", OwnerActor.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<StudioSettingsBody>());
    }

    private static readonly Guid OwnerActor = Guid.Parse("12121212-3434-4565-8787-909090909090");

    // ── #4086 — the logo row ──
    //
    // The row is a FlowUpload whose trigger IS the mark. These tests drive the CLIENT contract and the
    // rendered states rather than the crop canvas, which is JS and belongs to FlowUpload's own suite.

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderLogoRow(Guid tenantId, string? logoRef)
    {
        _settingsClient.Settings = new StudioSettingsDto(
            "Demo Studio", "1 St", "Kyiv", "123", null, "UTC",
            IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false, LogoRef: logoRef);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        return RenderStudioSettingsPage(tenantId);
    }

    [Fact]
    public void NoLogo_ShowsTheInitial_AndOffersNoRemove()
    {
        var cut = RenderLogoRow(Guid.NewGuid(), logoRef: null);
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ssb-prof button").Count));
        OpenRow(cut, 1);

        cut.WaitForAssertion(() =>
        {
            // Control: the sheet rendered, so the two negatives below are about its state.
            Assert.Single(cut.FindAll(".ssb-sheet-logo .ssb-logo-mark"));
            // Two words, two initials — the same StudioInitials rule the public surfaces use.
            Assert.Equal("DS", cut.Find(".ssb-sheet-logo .ssb-logo-initial").TextContent);
            Assert.Empty(cut.FindAll(".ssb-sheet-logo .ssb-logo-img"));
            // Nothing to remove — the affordance must not be offered for an action with no effect.
            Assert.Empty(cut.FindAll(".ssb-logo-remove"));
        });
    }

    // D52-P7(3)(6), #9865 — the space has ONE «Галерея»: a row with the count, a sheet whose «Додати» tile says the formats, the size and the number BEFORE a file is
    // chosen, and no second row for a cover (the first photo is the cover).
    [Fact]
    public void TheSpaceGallery_IsOneRowAndOneSheet_TheAddTileSaysTheLimits_AndThereIsNoCoverRow()
    {
        _settingsClient.Settings = new StudioSettingsDto(
            "Demo Studio", "1 St", "Kyiv", "123", null, "UTC",
            IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false, GalleryRefs: ["t.a.1", "t.a.2"]);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        JSInterop.Mode = JSRuntimeMode.Loose; // the tile grid attaches its drag script
        var cut = RenderStudioSettingsPage(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='gallery-row']")));
        // Control for the absence below: the page rendered its rows.
        Assert.Equal(3, cut.FindAll(".ssb-prof button").Count);
        Assert.DoesNotContain("Обкладинка", cut.Markup, StringComparison.Ordinal);

        cut.Find("[data-testid='gallery-row']").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("2", cut.Find(".ge-sub").TextContent, StringComparison.Ordinal);
            Assert.Contains("12", cut.Find(".ge-sub").TextContent, StringComparison.Ordinal);
            var limits = cut.FindAll(".ge-add-hint span").Select(x => x.TextContent.Trim()).ToList();
            Assert.Equal(3, limits.Count);
            Assert.Contains("JPEG, PNG, WebP", limits[0], StringComparison.Ordinal);
            Assert.Contains("10", limits[1], StringComparison.Ordinal);
            Assert.Contains("12", limits[2], StringComparison.Ordinal);
            Assert.DoesNotContain("Обкладинка", cut.Markup, StringComparison.Ordinal);
        });
    }

    // D52-P7(6), #9865 — the sheet says the formats and the size BEFORE a file is chosen: the board's second hint line, under «Без логотипа…».
    [Fact]
    public void TheLogoSheet_SaysTheFormatsAndTheSizeBeforeAFileIsChosen()
    {
        var cut = RenderLogoRow(Guid.NewGuid(), logoRef: null);
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ssb-prof button").Count));
        OpenRow(cut, 1);

        cut.WaitForAssertion(() =>
        {
            var hints = cut.FindAll(".ssb-sheet-hint").Select(h => h.TextContent.Trim()).ToList();
            Assert.Contains(hints, h => h.Contains("JPEG, PNG, WebP", StringComparison.Ordinal) && h.Contains("10", StringComparison.Ordinal));
            // The control: the older hint is still there, so the formats line is an addition, not a replacement.
            Assert.True(hints.Count >= 2);
        });
    }

    [Fact]
    public void Logo_ShowsTheMark_AndOffersRemove()
    {
        var cut = RenderLogoRow(Guid.NewGuid(), logoRef: "t.9f2c.a71b");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ssb-prof button").Count));
        OpenRow(cut, 1);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("/media/t.9f2c.a71b", cut.Find(".ssb-sheet-logo .ssb-logo-img").GetAttribute("src"));
            Assert.Empty(cut.FindAll(".ssb-sheet-logo .ssb-logo-initial"));
            Assert.Single(cut.FindAll(".ssb-logo-remove"));
        });
    }

    // D52-P7(2), boards SpaceEditLogo / DeskSpaceEditLogo (#9865): with a logo the sheet says «Upload another» and «Remove» in ONE column beside the preview, and the preview is not a control;
    // with none it says «Upload logo» and has no «Remove».
    [Fact]
    public void TheLogoSheet_SaysUploadAnotherAndRemoveInOneColumn_WhenThereIsALogo()
    {
        var cut = RenderLogoRow(Guid.NewGuid(), logoRef: "t.9f2c.a71b");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ssb-prof button").Count));
        OpenRow(cut, 1);

        cut.WaitForAssertion(() =>
        {
            var acts = cut.Find(".ssb-logo-acts");
            Assert.Equal("Upload another", acts.QuerySelector(".fu-label")!.TextContent.Trim());
            Assert.NotNull(acts.QuerySelector(".ssb-logo-remove"));
            Assert.Empty(cut.FindAll(".ssb-sheet-logo label .ssb-logo-mark"));
        });
    }

    [Fact]
    public void TheLogoSheet_SaysUploadLogo_AndHasNoRemove_WhenThereIsNone()
    {
        var cut = RenderLogoRow(Guid.NewGuid(), logoRef: null);
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ssb-prof button").Count));
        OpenRow(cut, 1);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Upload logo", cut.Find(".ssb-logo-acts .fu-label").TextContent.Trim());
            Assert.Empty(cut.FindAll(".ssb-logo-remove"));
        });
    }

    [Fact]
    public void Remove_ClearsTheLogo_ByPassingNull()
    {
        var cut = RenderLogoRow(Guid.NewGuid(), logoRef: "t.9f2c.a71b");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ssb-prof button").Count));
        OpenRow(cut, 1);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ssb-logo-remove")));

        cut.Find(".ssb-logo-remove").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_settingsClient.SetLogoCalled);
            // Null is what CLEARS it — a blank string would be refused by the aggregate.
            Assert.Null(_settingsClient.LastSetLogoRef);
            // And the sheet has fallen back to the initial, with nothing left to remove.
            Assert.Single(cut.FindAll(".ssb-sheet-logo .ssb-logo-initial"));
            Assert.Empty(cut.FindAll(".ssb-logo-remove"));
        });
    }

    // Removing a logo is a save like any other on this surface, so it owes the same quiet «Збережено»
    // the text rows show (#2943) — an image row that changes with no acknowledgement reads as
    // «nothing happened» for exactly the reason a text row did.
    [Fact]
    public void Remove_ShowsTheSameSavedConfirmationAsATextRow()
    {
        var cut = RenderLogoRow(Guid.NewGuid(), logoRef: "t.9f2c.a71b");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ssb-prof button").Count));
        OpenRow(cut, 1);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ssb-logo-remove")));

        cut.Find(".ssb-logo-remove").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-success", cut.Markup));
    }

    // A domain rejection on the logo lands under the LOGO row, not in the group message above the
    // business fields — and above all does not take the circuit down (the #2648 class).
    [Fact]
    public void RejectedLogoWrite_ShowsAnErrorUnderTheRow_AndDoesNotKillTheCircuit()
    {
        var cut = RenderLogoRow(Guid.NewGuid(), logoRef: "t.9f2c.a71b");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ssb-prof button").Count));
        OpenRow(cut, 1);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ssb-logo-remove")));
        _settingsClient.SetLogoThrows = "tenant.logo_ref_required";

        cut.Find(".ssb-logo-remove").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".ssb-msg"));
            // The surface is still alive and still rendering its own controls.
            Assert.Single(cut.FindAll(".ssb-sheet-logo .ssb-logo-mark"));
            Assert.DoesNotContain("flow-inline-message-success", cut.Markup);
        });
    }

    // ── #5501 — the studio's own curated gallery ──

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderGalleryRow(
        Guid tenantId, IReadOnlyList<string>? galleryRefs = null, string? uri = null)
    {
        _settingsClient.Settings = new StudioSettingsDto(
            "Demo Studio", "1 St", "Kyiv", "123", null, "UTC",
            IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false,
            GalleryRefs: galleryRefs);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        if (uri is not null)
            Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo(uri);
        return RenderStudioSettingsPage(tenantId);
    }

    private static FlowOS.Web.SEO.SpaceVisibilityChecklist Checklist(params FlowOS.Web.SEO.VisibilityItem[] open) =>
        new([.. Enum.GetValues<FlowOS.Web.SEO.VisibilityItem>().Where(item => item <= FlowOS.Web.SEO.VisibilityItem.PageAddress).Select(item => new FlowOS.Web.SEO.VisibilityItemState(
            item, !open.Contains(item), Count: item == FlowOS.Web.SEO.VisibilityItem.ClassesInTwoWeeks ? 24 : null,
            PageAddressIsPhone: item == FlowOS.Web.SEO.VisibilityItem.PageAddress && open.Contains(item)))]);

    // D52-V2 (#9982, boards SpacePage / VisibilityChecklist): «Видимість у пошуку · N з 8 ›» sits under the preview and above «Профіль», and opens the sheet. No checklist, no row — the page is whole without it.
    [Fact]
    public void TheVisibilityRow_ShowsTheCount_AboveTheProfile_AndIsAbsentWithoutAChecklist()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _settingsClient.Visibility = Checklist(FlowOS.Web.SEO.VisibilityItem.GoogleMapsLink, FlowOS.Web.SEO.VisibilityItem.PageAddress);
        var cut = RenderGalleryRow(Guid.NewGuid(), galleryRefs: null);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=visibility-row]")));

        Assert.Contains("6", cut.Find("[data-testid=visibility-count]").TextContent);
        Assert.Contains("8", cut.Find("[data-testid=visibility-count]").TextContent);
        Assert.DoesNotContain("ssb-vis-count--done", cut.Find("[data-testid=visibility-count]").ClassName);
        Assert.True(cut.Markup.IndexOf("data-testid=\"visibility-row\"", StringComparison.Ordinal) < cut.Markup.IndexOf("ssb-prof-head", StringComparison.Ordinal));

        var without = new StudioSettingsPageTests();
        without.JSInterop.Mode = JSRuntimeMode.Loose;
        var bare = without.RenderGalleryRow(Guid.NewGuid(), galleryRefs: null);
        bare.WaitForAssertion(() => Assert.Single(bare.FindAll("[data-testid=gallery-row]")));
        Assert.Empty(bare.FindAll("[data-testid=visibility-row]"));
    }

    // D52-P11 (#10630): «Профіль · N з 8 ›» on the space's card in «Меню» lands with `open=visibility` — the sheet is open on arrival; without it, it is not.
    [Theory]
    [InlineData("http://localhost/settings?place=space&active=space-profile&open=visibility", true)]
    [InlineData("http://localhost/settings?place=space&active=space-profile", false)]
    public void TheVisibilitySheet_IsOpenOnArrival_OnlyWhenTheAddressAsksForIt(string uri, bool open)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _settingsClient.Visibility = Checklist(FlowOS.Web.SEO.VisibilityItem.Description);

        var cut = RenderGalleryRow(Guid.NewGuid(), galleryRefs: null, uri: uri);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=visibility-row]")));
        Assert.Equal(open ? 1 : 0, cut.FindAll("[data-testid=visibility-sheet]").Count);
    }

    // D52-P11 (#10630, layer 2): opened from the space's reminder in «Потребує дії» (`from=actual`), the sheet offers «Більше не нагадувати»; pressing it keeps the
    // reminder hidden for good against THIS space and closes the sheet. Opened from the card in «Меню», it does not offer it.
    [Theory]
    [InlineData("http://localhost/settings?place=space&active=space-profile&open=visibility&from=actual", true)]
    [InlineData("http://localhost/settings?place=space&active=space-profile&open=visibility", false)]
    public async Task TheVisibilitySheet_OffersToStopReminding_OnlyFromTheReminder(string uri, bool offered)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _settingsClient.Visibility = Checklist(FlowOS.Web.SEO.VisibilityItem.Description);
        var reminders = NSubstitute.Substitute.For<FlowOS.Web.Profile.IProfileReminderClient>();
        Services.AddSingleton(reminders);
        var tenant = Guid.NewGuid();

        var cut = RenderGalleryRow(tenant, galleryRefs: null, uri: uri);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=visibility-sheet]")));
        Assert.Equal(offered ? 1 : 0, cut.FindAll("[data-testid=visibility-hide-reminder]").Count);
        if (!offered)
            return;

        await cut.InvokeAsync(() => cut.Find("[data-testid=visibility-hide-reminder]").Click());

        await NSubstitute.SubstituteExtensions.Received(reminders, 1).HideAsync(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(OwnerActor),
            NSubstitute.Arg.Is<FlowOS.Web.Profile.ProfileReminder>(r => r.Role == FlowOS.Web.Profile.ProfileReminderRole.Space && r.Subject == tenant), NSubstitute.Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=visibility-sheet]")));
    }

    [Fact]
    public void TheVisibilityCountIsGreen_WhenEverythingIsDone()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _settingsClient.Visibility = Checklist();
        var cut = RenderGalleryRow(Guid.NewGuid(), galleryRefs: null);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=visibility-row]")));

        Assert.Contains("ssb-vis-count--done", cut.Find("[data-testid=visibility-count]").ClassName);
    }

    [Fact]
    public void TheVisibilitySheet_ListsEightItems_WithAKeyOnlyOnTheOpenOnes_AndTheKeyOpensThePlaceThatFixesIt()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _settingsClient.Visibility = Checklist(FlowOS.Web.SEO.VisibilityItem.Description, FlowOS.Web.SEO.VisibilityItem.PageAddress);
        var cut = RenderGalleryRow(Guid.NewGuid(), galleryRefs: null);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=visibility-row]")));
        cut.Find("[data-testid=visibility-row]").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=visibility-sheet]")));

        var items = cut.FindAll(".vcs-item");
        Assert.Equal(8, items.Count);
        Assert.Equal(2, cut.FindAll(".vcs-fix").Count);
        Assert.Equal(6, cut.FindAll(".vcs-mark--done").Count);
        Assert.Contains("24", cut.Find("[data-item=ClassesInTwoWeeks] .vcs-fact").TextContent);
        // The page address that is a phone number says so, and its key is «Змінити», not «Додати».
        Assert.NotEmpty(cut.FindAll("[data-item=PageAddress] .vcs-sub"));

        // «Опис» is open: its key opens the same sheet the row «Опис» opens.
        cut.Find("[data-item=Description] .vcs-fix").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=visibility-sheet]")));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sfs")));
    }

    private static FlowOS.Web.Platform.FirstTouchSources NewBookingsOf(params (FlowOS.BuildingBlocks.Domain.Attribution.AttributionChannel? Channel, int Count)[] rows) =>
        new([new DateOnly(2026, 10, 19), new DateOnly(2026, 10, 26), new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 9)],
            [.. rows.Select(r => new FlowOS.Web.Platform.FirstTouchSourceRow(r.Channel, [0, 0, 0, r.Count]))]);

    // D52-V2a (#9982, board SpacePage / VisibilityChecklist): the row says «N нових записів за 4 тижні», and the sheet's block «Нові записи · 4 тижні» lists the sources with their counts. A read that failed draws neither — never a zero.
    [Fact]
    public void TheVisibilityRow_CarriesTheNewBookingsCaption_AndTheSheetListsTheSources()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _settingsClient.Visibility = Checklist(FlowOS.Web.SEO.VisibilityItem.GoogleMapsLink);
        _settingsClient.NewBookings = NewBookingsOf((FlowOS.BuildingBlocks.Domain.Attribution.AttributionChannel.Organic, 5), (FlowOS.BuildingBlocks.Domain.Attribution.AttributionChannel.Direct, 4), (null, 3));
        var cut = RenderGalleryRow(Guid.NewGuid(), galleryRefs: null);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=visibility-row]")));

        Assert.Contains("12", cut.Find("[data-testid=visibility-new-caption]").TextContent);

        cut.Find("[data-testid=visibility-row]").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=visibility-new-bookings]")));

        Assert.Equal(["Organic", "Direct", "Other"], cut.FindAll(".vcs-src-row").Select(r => r.GetAttribute("data-source") ?? "").ToArray());
        Assert.Contains("12", cut.Find("[data-testid=visibility-new-line]").TextContent);
        Assert.Equal("5", cut.Find("[data-source=Organic] .vcs-src-count").TextContent.Trim());
    }

    [Fact]
    public void TheNewBookingsBlock_SaysSoWhenThereAreNone_AndIsAbsentWhenTheReadFailed()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _settingsClient.Visibility = Checklist();
        _settingsClient.NewBookings = NewBookingsOf();
        var none = RenderGalleryRow(Guid.NewGuid(), galleryRefs: null);
        none.WaitForAssertion(() => Assert.Single(none.FindAll("[data-testid=visibility-row]")));
        Assert.Contains("0", none.Find("[data-testid=visibility-new-caption]").TextContent);
        none.Find("[data-testid=visibility-row]").Click();
        none.WaitForAssertion(() => Assert.NotEmpty(none.FindAll("[data-testid=visibility-new-empty]")));
        Assert.Empty(none.FindAll(".vcs-src-row"));

        var failed = new StudioSettingsPageTests();
        failed.JSInterop.Mode = JSRuntimeMode.Loose;
        failed._settingsClient.Visibility = Checklist();
        failed._settingsClient.NewBookings = null;
        var cut = failed.RenderGalleryRow(Guid.NewGuid(), galleryRefs: null);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=visibility-row]")));
        Assert.Empty(cut.FindAll("[data-testid=visibility-new-caption]"));
        cut.Find("[data-testid=visibility-row]").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=visibility-sheet]")));
        Assert.Empty(cut.FindAll("[data-testid=visibility-new-bookings]"));
    }

    // #7444, D52-P7 (boards SpacePage, SpaceEditGallery): the gallery is one row «Галерея  5 з 12 ›» that opens a sheet with the grid; there is no inline section.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> OpenGallerySheet(IReadOnlyList<string>? refs)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var cut = RenderGalleryRow(Guid.NewGuid(), galleryRefs: refs);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=gallery-row]")));
        cut.Find("[data-testid=gallery-row]").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgs")));
        return cut;
    }

    [Fact]
    public void GalleryRow_SaysTheCountOfPhotos_AndThereIsNoInlineGalleryOrCoverRow()
    {
        var cut = RenderGalleryRow(Guid.NewGuid(), galleryRefs: ["t.gallery.a", "t.gallery.b"]);

        cut.WaitForAssertion(() => Assert.Contains("2", cut.Find("[data-testid=gallery-row] .ssb-prof-val").TextContent, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".gallery-cell"));
        Assert.DoesNotContain("Cover", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void GallerySheet_Empty_ShowsTheEmptyHint_AndNoTiles()
    {
        var cut = OpenGallerySheet(null);

        Assert.Empty(cut.FindAll(".gre-tile"));
        Assert.NotEmpty(cut.FindAll(".ge-sub"));
    }

    [Fact]
    public void GallerySheet_WithPhotos_ShowsOneTilePerRef_TheFirstIsTheCover()
    {
        var cut = OpenGallerySheet(["t.gallery.a", "t.gallery.b"]);

        Assert.Equal(2, cut.FindAll(".gre-tile").Count);
        Assert.Single(cut.FindAll(".gre-tile--cover"));
        Assert.Equal("t.gallery.a", cut.Find(".gre-tile--cover").GetAttribute("data-ref"));
    }

    [Fact]
    public async Task GallerySheet_MovingAPhotoEarlier_IsStaged_AndWrittenBySave()
    {
        var cut = OpenGallerySheet(["t.gallery.a", "t.gallery.b"]);

        // The handle of the second photo, one place earlier by the arrow key: it becomes the cover, but nothing is written until «Зберегти».
        cut.FindAll(".gre-handle")[1].KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowLeft" });
        cut.WaitForAssertion(() => Assert.Equal("t.gallery.b", cut.Find(".gre-tile--cover").GetAttribute("data-ref")));
        Assert.Equal(["t.gallery.a", "t.gallery.b"], _settingsClient.Settings?.GalleryRefs);

        await PressSaveAsync(cut);

        cut.WaitForAssertion(() => Assert.Equal(["t.gallery.b", "t.gallery.a"], _settingsClient.Settings?.GalleryRefs));
    }

    [Fact]
    public async Task GallerySheet_RemovingAPhoto_IsStaged_AndWrittenBySave()
    {
        var cut = OpenGallerySheet(["t.gallery.a", "t.gallery.b"]);

        cut.FindAll(".gre-remove")[0].Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".gre-tile")));
        Assert.Equal(2, _settingsClient.Settings?.GalleryRefs?.Count);

        await PressSaveAsync(cut);

        cut.WaitForAssertion(() => Assert.Equal(["t.gallery.b"], _settingsClient.Settings?.GalleryRefs));
    }

    // A domain rejection on the write lands in the sheet, and does not take the circuit down (the #2648 class); the sheet stays open.
    [Fact]
    public async Task GallerySheet_RejectedRemove_ShowsAnError_AndStaysOpen()
    {
        var cut = OpenGallerySheet(["t.gallery.a"]);
        _settingsClient.RemoveGalleryItemThrows = "tenant.gallery_item_not_found";
        cut.Find(".gre-remove").Click();

        await PressSaveAsync(cut);

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".sgs"));
            Assert.NotEmpty(cut.FindAll(".flow-inline-message-warning"));
        });
        Assert.Equal(["t.gallery.a"], _settingsClient.Settings?.GalleryRefs);
    }

    private sealed class FakeStudioSettingsClient : IStudioSettingsClient
    {
        public StudioSettingsDto? Settings { get; set; }
        public FlowOS.Web.SEO.SpaceVisibilityChecklist? Visibility { get; set; }
        public FlowOS.Web.Platform.FirstTouchSources? NewBookings { get; set; }

        public Task<FlowOS.Web.Platform.FirstTouchSources?> GetNewBookingsBySourceAsync(TenantId tenantId, CancellationToken cancellationToken) =>
            Task.FromResult(NewBookings);

        public Task<FlowOS.Web.SEO.SpaceVisibilityChecklist?> GetVisibilityChecklistAsync(TenantId tenantId, CancellationToken cancellationToken) =>
            Task.FromResult(Visibility);
        public bool? GoogleEnabled { get; private set; }
        public bool? FacebookEnabled { get; private set; }
        public bool UpdateCalled { get; private set; }
        public bool DisciplinesSetCalled { get; private set; }
        public string? UpdateThrows { get; set; }

        public Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            if (GoogleEnabled is { } g && Settings is not null)
                Settings = Settings with { IsGoogleSignInEnabled = g };
            if (FacebookEnabled is { } f && Settings is not null)
                Settings = Settings with { IsFacebookSignInEnabled = f };
            return Task.FromResult(Settings);
        }

        public Task UpdateAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? telephone, string? googleBusinessProfileUrl, string timeZoneId, double? latitude, double? longitude, CancellationToken cancellationToken)
        {
            UpdateCalled = true;
            LastStreetAddress = streetAddress;
            LastAddressLocality = addressLocality;
            LastLatitude = latitude;
            LastLongitude = longitude;
            if (UpdateThrows is not null)
                throw new InvalidOperationException(UpdateThrows);
            return Task.CompletedTask;
        }

        public string? LastStreetAddress { get; private set; }
        public string? LastAddressLocality { get; private set; }
        public double? LastLatitude { get; private set; }
        public double? LastLongitude { get; private set; }

        public Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
        {
            GoogleEnabled = enabled;
            return Task.CompletedTask;
        }

        public Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
        {
            FacebookEnabled = enabled;
            return Task.CompletedTask;
        }

        public int? LastSetCancellationWindowHours { get; private set; }

        public Task SetCancellationWindowHoursAsync(TenantId tenantId, int hours, CancellationToken cancellationToken)
        {
            LastSetCancellationWindowHours = hours;
            return Task.CompletedTask;
        }

        public string? Slug { get; set; } = "demo-studio";

        public Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult(Slug);


        public Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<string>>([]);

        public Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
        {
            DisciplinesSetCalled = true;
            return Task.CompletedTask;
        }

        // #4086 — the logo row. `UploadLogoThrows` reproduces a media store that is down, which is the
        // one failure that must NOT reach the domain or change tenant state.
        public bool UploadLogoThrows { get; set; }
        public string? SetLogoThrows { get; set; }
        public string? LastSetLogoRef { get; private set; }
        public bool SetLogoCalled { get; private set; }
        public string UploadedLogoRef { get; set; } = "t.abc.def";

        public Task<string> UploadLogoAsync(TenantId tenantId, string contentType, byte[] bytes, CancellationToken cancellationToken)
        {
            if (UploadLogoThrows)
                throw new InvalidOperationException("media store unavailable");
            return Task.FromResult(UploadedLogoRef);
        }

        public Task SetLogoAsync(TenantId tenantId, string? logoRef, CancellationToken cancellationToken)
        {
            SetLogoCalled = true;
            LastSetLogoRef = logoRef;
            if (SetLogoThrows is not null)
                throw new InvalidOperationException(SetLogoThrows);
            if (Settings is not null)
                Settings = Settings with { LogoRef = logoRef };
            return Task.CompletedTask;
        }

        public Task SetBillingContactEmailAsync(TenantId tenantId, string? email, CancellationToken cancellationToken)
        {
            if (Settings is not null)
                Settings = Settings with { BillingContactEmail = email };
            return Task.CompletedTask;
        }

        // #5447 — records what the surface saved, so a test can assert the field reached the client at all.
        public string? LastSetAbout { get; private set; }
        public bool SetAboutCalled { get; private set; }

        public string? LastSetAccent { get; private set; }
        public int SetAccentCalls { get; private set; }

        public Task SetAccentAsync(TenantId tenantId, string? hex, CancellationToken cancellationToken)
        {
            SetAccentCalls++;
            LastSetAccent = hex;
            if (Settings is not null)
                Settings = Settings with { AccentHex = hex };
            return Task.CompletedTask;
        }

        public bool RenameCalled { get; private set; }
        public string? LastRename { get; private set; }

        public Task RenameAsync(TenantId tenantId, string name, CancellationToken cancellationToken)
        {
            RenameCalled = true;
            LastRename = name;
            if (Settings is not null)
                Settings = Settings with { Name = name };
            return Task.CompletedTask;
        }

        public Task SetAboutAsync(TenantId tenantId, string? about, CancellationToken cancellationToken)
        {
            SetAboutCalled = true;
            LastSetAbout = about;
            if (Settings is not null)
                Settings = Settings with { About = about };
            return Task.CompletedTask;
        }

        // #5499 — records the last network/value pair saved, so a test can assert one row's commit
        // reached the client without disturbing the others (same posture as LastSetAbout above).
        public SocialNetwork? LastSetSocialNetwork { get; private set; }
        public string? LastSetSocialValue { get; private set; }
        public string? SetSocialLinkThrows { get; set; }

        public Task SetSocialLinkAsync(TenantId tenantId, SocialNetwork network, string? value, CancellationToken cancellationToken)
        {
            LastSetSocialNetwork = network;
            LastSetSocialValue = value;
            if (SetSocialLinkThrows is not null)
                throw new InvalidOperationException(SetSocialLinkThrows);
            return Task.CompletedTask;
        }

        // #5501 — the studio's own curated gallery. Same shape as the logo fake above: a mutable list on
        // the fake mirrors what the real client re-reads from the aggregate after each mutation.
        public string? AddGalleryItemThrows { get; set; }
        public string? RemoveGalleryItemThrows { get; set; }
        public string UploadedGalleryRef { get; set; } = "t.gallery.abc";

        public Task<StudioSettingsDto> AddGalleryItemAsync(TenantId tenantId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
        {
            if (AddGalleryItemThrows is not null)
                throw new InvalidOperationException(AddGalleryItemThrows);

            var refs = (Settings?.GalleryRefs ?? []).Append(UploadedGalleryRef).ToList();
            Settings = Settings! with { GalleryRefs = refs };
            return Task.FromResult(Settings);
        }

        public Task<StudioSettingsDto> RemoveGalleryItemAsync(TenantId tenantId, string itemRef, CancellationToken cancellationToken)
        {
            if (RemoveGalleryItemThrows is not null)
                throw new InvalidOperationException(RemoveGalleryItemThrows);

            var refs = (Settings?.GalleryRefs ?? []).Where(r => r != itemRef).ToList();
            Settings = Settings! with { GalleryRefs = refs };
            return Task.FromResult(Settings);
        }

        public List<(string? Street, string? City, string? Note, double? Lat, double? Lng)> AddressChanges { get; } = [];

        public Task ChangeAddressAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? addressNote, double? latitude, double? longitude, CancellationToken cancellationToken)
        {
            AddressChanges.Add((streetAddress, addressLocality, addressNote, latitude, longitude));
            Settings = Settings! with
            {
                StreetAddress = streetAddress,
                AddressLocality = addressLocality,
                AddressNote = addressNote,
                Latitude = latitude,
                Longitude = longitude,
            };
            return Task.CompletedTask;
        }

        public List<string?> DistrictChanges { get; } = [];

        public Task ChangeDistrictAsync(TenantId tenantId, string actor, string? districtSlug, CancellationToken cancellationToken)
        {
            DistrictChanges.Add(districtSlug);
            Settings = Settings! with { AddressDistrict = districtSlug };
            return Task.CompletedTask;
        }

        public Task<StudioSettingsDto> ReorderGalleryAsync(TenantId tenantId, IReadOnlyList<string> order, CancellationToken cancellationToken)
        {
            Settings = Settings! with { GalleryRefs = order };
            return Task.FromResult(Settings);
        }
    }
}
