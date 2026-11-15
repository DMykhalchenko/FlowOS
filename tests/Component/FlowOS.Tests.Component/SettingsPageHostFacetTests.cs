using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Infrastructure;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Admin.Settings;
using FlowOS.Web.Components.Pages.Settings;
using FlowOS.Web.Components.Pages.Admin.Settings.Telegram;
using FlowOS.Web.Messenger;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #1890 — the host settings surface (base + Студія + Дисципліни + Сповіщення …), now the «Простір» section of the
// unified /settings tree (#6951). Covers category rendering/switching and the retired sub-route redirects.
public sealed class SettingsPageHostFacetTests : FlowOSTestContext
{
    // A LIVENESS BOUND, NOT A PERFORMANCE ASSERTION (#2588).
    //
    // These tests assert an ORDER — the shell must not mount while the gate query is in flight, and the
    // body's query must start only after it resolves. How LONG the render takes is not the claim, so the
    // timeout exists only so a hung render fails instead of hanging forever.
    //
    // bUnit's default is 1 second. That is a bet on the machine being idle, and the daemon's CI runner is
    // not: it runs this assembly beside integration suites that are simultaneously starting Testcontainers
    // PostgreSQL containers. A 10s bound was already tried here and main still went red three times in one
    // evening — the test needed 13 seconds and was called broken for being slow, which is a lie that costs
    // the whole team, because a red main nobody believes is a red main nobody reads.
    //
    // Raising this weakens NOTHING: every assertion below still fails if the shell never renders, if the
    // body's query fires early, or if it fires twice.
    private static readonly TimeSpan Liveness = TimeSpan.FromSeconds(30);

    private readonly TenantId _tenantId = TenantId.New();
    private readonly FakeIntegrationsAdminClient _integrations = new();

    public SettingsPageHostFacetTests()
    {

        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
        Services.AddSingleton<IStudioSettingsClient>(new FakeStudioSettingsClient());
        Services.AddSingleton<IMessengerAdminClient>(new FakeMessengerAdminClient());
        // #7063 — the «Приміщення» category now lists halls, so its body reads them (an empty list is enough here).
        var halls = Substitute.For<IHostCalendarClient>();
        halls.GetHallsAsync(default, default).ReturnsForAnyArgs(Task.FromResult<IReadOnlyList<HallView>>([]));
        Services.AddSingleton(halls);
        // #7061 — likewise «Викладачі»; one row so the «Керувати» link to the roster is rendered.
        var instructors = Substitute.For<IStudioInstructorClient>();
        instructors.GetInstructorsAsync(default, default).ReturnsForAnyArgs(
            Task.FromResult<IReadOnlyList<StudioInstructorDto>>([new(Guid.NewGuid(), "Olena", null)]));
        Services.AddSingleton(instructors);
        Services.AddSingleton<IOptions<MetaAppOptions>>(
            Options.Create(new MetaAppOptions { AppId = "test-app-id", AppSecret = "test-app-secret" }));
        Services.AddSingleton<ITelegramAdminClient>(new FakeTelegramAdminClient());
        Services.AddSingleton<IIntegrationsAdminClient>(_integrations);
        Services.AddSingleton<IDisciplineTaxonomyReader>(new NullTaxonomyReader());
        Services.AddSingleton<AdminDisciplineGateState>();
        Services.AddSingleton<IAuthenticationSchemeProvider>(
            new AuthenticationSchemeProvider(Options.Create(new AuthenticationOptions())));
    }

    [Fact]
    public void NoActiveHardGate_OpensTheRequestedCategory_AppearanceBodyIsNotRendered()
    {
        var cut = RenderPage(activeQuery: "space-profile");

        // #2064 — the redundant «Вигляд» (theme+language) category was removed from the host ring at the time
        // and is back under Акаунт in the unified tree; it renders only when chosen, never alongside another.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sgl")), Liveness);
        Assert.NotEmpty(cut.FindAll(".sgl-row.is-active"));
        Assert.DoesNotContain("appearance-settings-body", cut.Markup);
    }

    [Fact]
    public void SwitchingToTelegram_RendersTelegramBody()
    {
        // Deep-link to the Telegram category (the ring only renders the active + its neighbours, so a
        // far category isn't clickable directly) and assert its body renders.
        var cut = RenderPage(activeQuery: "telegram");
        cut.WaitForAssertion(() => Assert.Contains("BotFather", cut.Markup), Liveness);
    }

    [Fact]
    public void DeepLink_ActiveStudio_OpensStudioCategory()
    {
        var cut = RenderPage(activeQuery: "space-profile");
        cut.WaitForAssertion(() => Assert.Contains("ssb-prof", cut.Markup), Liveness);
    }

    // #9236 — prod: «Collection was modified» in SupplyParameterFromQueryValueProvider.OnLocationChanged on /settings?active=. The category bodies hold
    // [SupplyParameterFromQuery]; one disposed INSIDE the navigation turn (the provider's walk) breaks the navigation. So the swap must come after it.
    [Fact]
    public async Task ChangingActive_SwapsTheCategoryBody_AfterTheNavigationTurn_NotInsideIt()
    {
        var cut = RenderPage(activeQuery: "telegram");
        cut.WaitForAssertion(() => Assert.Contains("BotFather", cut.Markup), Liveness);

        var nav = Services.GetRequiredService<NavigationManager>();
        string? insideTheTurn = null;
        await cut.InvokeAsync(() =>
        {
            nav.NavigateTo("/settings?active=space-profile");
            insideTheTurn = cut.Markup;
        });

        Assert.Contains("BotFather", insideTheTurn!);
        cut.WaitForAssertion(() =>
        {
            Assert.Contains("ssb-prof", cut.Markup);
            Assert.DoesNotContain("BotFather", cut.Markup);
        }, Liveness);
    }

    // #2564 — space authoring moved out of the calendar into settings + the host wizard. Since #7063 the category is
    // the «Приміщення» card grid (RoomsSettingsBody); what it must still carry is the way to create a hall.
    [Fact]
    public void DeepLink_ActiveRooms_RendersTheAddRowToTheNewHallForm()
    {
        var cut = RenderPage(activeQuery: "rooms");
        cut.WaitForAssertion(
            () => Assert.Contains(cut.FindAll("a"), a => a.GetAttribute("href") == "/practitioner/venues/new"),
            Liveness);
    }

    // #4764 — instructors get their own category; since #7443 it is the «Ведучі» list with «+ Додати інструктора» at the
    // bottom (the board has no «Керувати» row — edit and removal move into the leader's sheet).
    [Fact]
    public void DeepLink_ActiveDisciplines_RendersOnlyOneCategoryStrip_NotTheStandaloneDisciplineGateDrum()
    {
        // #2019 — AdminDisciplinesSettingsBody used to embed the full <DisciplineGate> (which owns
        // its OWN category drum + dock), inside the settings drum's OWN ring — two tab strips
        // stacked. The disciplines body must own only the picker (DisciplineChips), not a second drum.
        var cut = RenderPage(activeQuery: "space-disciplines");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-row.is-active")), Liveness);

        Assert.Single(cut.FindAll(".sgl"));
        Assert.Empty(cut.FindAll(".disc-gate"));
        Assert.Empty(cut.FindAll(".fdrum"));
    }

    // #5611 — outside the hard gate the disciplines category is an ordinary settings row: no dock, no
    // page-level Save button, autosave-on-toggle with the quiet #2943 confirmation. Before this fix
    // AdminDisciplinesSettingsBody kept the Save/Guide/Close dock wired even after the gate cleared.
    [Fact]
    public void DeepLink_ActiveDisciplines_OutsideHardGate_TogglingSavesInline_WithNoDock()
    {
        var studioClient = new SpyStudioSettingsClient(disciplinesWelcomed: ["Hatha"]);
        Services.RemoveAll<IStudioSettingsClient>();
        Services.AddSingleton<IStudioSettingsClient>(studioClient);
        // The board SpaceDisc (#8317) offers what the catalogue holds and the taxonomy accepts — the real document, as in production.
        var document = File.ReadAllText(RepoFile("config", "disciplines", "taxonomy.json"));
        Services.RemoveAll<IDisciplineTaxonomyReader>();
        Services.AddSingleton<IDisciplineTaxonomyReader>(FlowOS.Modules.Practitioner.Application.Taxonomy.JsonDisciplineTaxonomyReader.FromJson(document));
        Services.RemoveAll<FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader>();
        Services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader>(FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCatalogueReader.FromJson([document]));

        var cut = RenderPage(activeQuery: "space-disciplines");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[name=space-disc-chosen-Hatha]")), Liveness);

        // Not gated (disciplines already welcomed) — the shell dock must not be wired for this category.
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.False(dock.ContextActive);
        Assert.Empty(cut.FindAll(".settings-save-row"));

        cut.Find("[name=space-disc-chosen-Hatha]").Click();

        cut.WaitForAssertion(() => Assert.True(studioClient.SetDisciplinesCalled), Liveness);
        Assert.Contains("flow-inline-message-success", cut.Markup);
        // Still on the disciplines category — an inline save never navigates away.
        Assert.NotEmpty(cut.FindAll(".sdb-fold"));
    }

    // #8317 layer 3 — under the hard gate the same board is the body: nothing is chosen yet, the save key is dead until one is, a tap only chooses, and the dock key saves.
    [Fact]
    public async Task DeepLink_ActiveDisciplines_UnderTheHardGate_IsTheBoard_ATapOnlyChooses_AndTheDockKeySaves()
    {
        var studioClient = new SpyStudioSettingsClient(disciplinesWelcomed: []);
        Services.RemoveAll<IStudioSettingsClient>();
        Services.AddSingleton<IStudioSettingsClient>(studioClient);
        var document = File.ReadAllText(RepoFile("config", "disciplines", "taxonomy.json"));
        Services.RemoveAll<IDisciplineTaxonomyReader>();
        Services.AddSingleton<IDisciplineTaxonomyReader>(FlowOS.Modules.Practitioner.Application.Taxonomy.JsonDisciplineTaxonomyReader.FromJson(document));
        Services.RemoveAll<FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader>();
        Services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader>(FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCatalogueReader.FromJson([document]));

        var cut = RenderPage(activeQuery: "space-disciplines");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sdb-fold")), Liveness);

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.True(dock.ContextActive);
        Assert.False(dock.CanSave);

        cut.FindAll(".sdb-fold")[0].Click();
        cut.Find(".sdb-chip[name^=space-disc-]").Click();

        Assert.True(dock.CanSave);
        Assert.False(studioClient.SetDisciplinesCalled);

        await cut.InvokeAsync(() => dock.Current!.OnSave.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(studioClient.SetDisciplinesCalled), Liveness);
        Assert.Single(studioClient.LastSetDisciplines!);
    }

    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine([dir.FullName, .. parts])))
            dir = dir.Parent;
        return Path.Combine([dir!.FullName, .. parts]);
    }

    // #1313 — the new «Інтеграції» tab: one group per provider, a health row per capability, and a
    // Disconnect action ONLY on a revocable (connected) capability.
    [Fact]
    public void DeepLink_ActiveIntegrations_RendersProviderHealth_AndRevokeOnlyForConnected()
    {
        var cut = RenderPage(activeQuery: "integrations");
        cut.WaitForAssertion(() => Assert.Contains("Google", cut.Markup), Liveness);
        // «Інші підключення» (#8318): the Google row, revocable, opens a sheet; the Meta row of the fake is not listed (meta-integration-v2
        // §3.7, #10243) — Meta lives in the one «Facebook та Instagram» row of «Канали простору».
        Assert.Single(cut.FindAll("[name^=other-]"));
        Assert.Single(cut.FindAll(".isb-line-open[name^=other-]"));
        Assert.Empty(cut.FindAll("[name^=other-Meta]"));
        Assert.Single(cut.FindAll("[name=messenger-row]"));
    }

    [Fact]
    public void RevokingAConnectedCapability_CallsTheClient_AndDropsTheButton()
    {
        var cut = RenderPage(activeQuery: "integrations");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".isb-line-open[name^=other-]")), Liveness);

        cut.Find(".isb-line-open[name^=other-]").Click();
        cut.Find(".isb-sheet button").Click();

        cut.WaitForAssertion(() => Assert.Equal(1, _integrations.RevokeCalls), Liveness);
        Assert.Equal("Google:SocialLogin", _integrations.LastRevoked);
        // Reloaded status now reports it non-revocable, so the row has nothing to open any more and the sheet is closed.
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".isb-line-open[name^=other-]")), Liveness);
        Assert.Empty(cut.FindAll(".isb-sheet"));
    }

    [Fact]
    public void OldStudioRoute_RedirectsToDrumWithActiveStudio()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, MakeAuthState())
            .AddChildContent<StudioSettingsPage>());

        cut.WaitForAssertion(() => Assert.EndsWith("/settings?active=space-profile", nav.Uri), Liveness);
    }

    [Fact]
    public void OldTelegramRoute_RedirectsToDrumWithActiveTelegram()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, MakeAuthState())
            .AddChildContent<TelegramSettingsPage>());

        cut.WaitForAssertion(() => Assert.EndsWith("/settings?active=telegram", nav.Uri), Liveness);
    }

    // #2453 — the crash this guards: the page resolves the discipline hard-gate in OnInitializedAsync via
    // IStudioSettingsClient, while its FIRST render already mounted StudioSettingsBody (default category
    // "studio"), whose own load goes through the SAME circuit-scoped client — and therefore the same EF
    // DbContext. Two concurrent operations on one context is what EF refuses, and /admin/settings died
    // with «Something went wrong» for every Host. The fix holds the shell back until the gate resolves,
    // which serialises them by construction. The invariant, stated as a test: while the gate query is in
    // flight, NO category body may have started a query of its own.
    [Fact]
    public async Task GateResolveInFlight_NoCategoryBodyMounts_AndNoSecondClientCallIsStarted()
    {
        var gate = new BlockingStudioSettingsClient();
        Services.RemoveAll<IStudioSettingsClient>();
        Services.AddSingleton<IStudioSettingsClient>(gate);

        var cut = RenderPage(activeQuery: "space-profile");

        // Gate query is awaiting: the shell (and with it every body) must not be on screen yet, and the
        // body's own GetAsync must not have been called — that call IS the concurrent operation.
        cut.WaitForAssertion(() => Assert.Equal(1, gate.DisciplinesCalls), Liveness);
        Assert.Empty(cut.FindAll(".sgl"));
        Assert.Equal(0, gate.GetCalls);

        // Release on the renderer's dispatcher: the awaiting OnInitializedAsync continuation must resume
        // inside the renderer's sync context, or the re-render it triggers races the assertions below
        // (the first version of this test released the gate from the test thread and was itself flaky —
        // fitting, for a test about a race).
        await cut.InvokeAsync(gate.ReleaseGate);

        // Once the gate has resolved, the shell renders and the space body loads — sequentially. Two
        // GetAsync calls now, both AFTER the gate (so the in-flight GetCalls==0 invariant above is
        // untouched): #2908's studio-name fetch for the «Студія: {name}» owner-section heading (awaited in
        // OnInitializedAsync before the shell mounts), then the studio body's own load. Both go through the
        // scope-isolated client (ADR-0014), so neither shares the gate's context even were they concurrent.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sgl")), Liveness);
        cut.WaitForAssertion(() => Assert.Equal(2, gate.GetCalls), Liveness);
    }

    // #2908 — the host's ring merges personal + studio categories under owner-boundary sections so the
    // platform-vs-tenant boundary (ADR-0009) stays legible even though the entry and visual surface are one:
    // «Ваш акаунт» (personal) and «Студія: {name}» (the studio's own name), split by the account-menu hairline.
    [Fact]
    public void HostRing_GroupsCategoriesIntoOwnerSections()
    {
        var cut = RenderPage(activeQuery: "space-profile");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sgl")), Liveness);

        var sections = cut.FindAll(".sgl-heading").Select(s => s.TextContent).ToList();
        Assert.Contains("Account", sections);
        Assert.Contains("Space · Studio", sections); // FakeStudioSettingsClient.Name = "Studio"
    }

    // #3978 — a host inside the disciplines hard gate is forced onto «disciplines» whatever `active=`
    // asks for, so MessengerSettingsBody never mounts and the `messenger=` outcome it would have read
    // was silently dropped: the admin came back from a refused connect to a page that said nothing.
    // The gate is not weakened — the outcome is stated on the page the gate lands them on.
    [Theory]
    [InlineData("error", "Could not connect the page")]
    [InlineData("unconfigured", "no Meta app configured")]
    [InlineData("connected", "page connected")]
    public void HardGated_MessengerConnectResult_IsStatedOnTheGatedPage(string result, string expected)
    {
        UseHardGatedTenant();

        var cut = RenderPage(uri: $"/settings?active=messenger&messenger={result}");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".stg-outcome")), Liveness);
        Assert.Contains(expected, cut.Find(".stg-outcome").TextContent, StringComparison.OrdinalIgnoreCase);
        // The gate still holds: the requested category did not open.
        Assert.Empty(cut.FindAll(".msb-grp"));
    }

    // The outcome is one-shot. Nothing else strips the param (the category switch only mutates a field),
    // so left in place it would re-announce the same sentence on every re-entry to the page — including
    // after the state it describes has changed. Same consume-on-first-render rule MessengerSettingsBody
    // applies, and for the same measured reason it happens in OnAfterRender, not where the param is read.
    [Fact]
    public void HardGated_MessengerConnectResult_IsConsumedFromTheUrl()
    {
        UseHardGatedTenant();
        var nav = Services.GetRequiredService<NavigationManager>();

        var cut = RenderPage(uri: "/settings?active=messenger&messenger=connected");

        cut.WaitForAssertion(() => Assert.DoesNotContain("messenger=connected", nav.Uri), Liveness);
        Assert.Contains("active=messenger", nav.Uri);
    }

    // When the Messenger category DOES open, the body owns the outcome — the page must not state it a
    // second time above the body that is already saying it.
    [Fact]
    public void NotGated_MessengerCategoryOpens_PageDoesNotDuplicateTheOutcome()
    {
        var cut = RenderPage(uri: "/settings?active=messenger&messenger=error");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sgl")), Liveness);
        Assert.Empty(cut.FindAll(".stg-outcome"));
    }

    private void UseHardGatedTenant()
    {
        Services.RemoveAll<IStudioSettingsClient>();
        Services.AddSingleton<IStudioSettingsClient>(new FakeStudioSettingsClient(disciplinesWelcomed: []));
    }

    // #9343 layer 8 (D52-N9 / D52-N12, boards SettingsPlace*, DeskSettingsPlace*): `?place=space` narrows the page to the space — «‹» to the menu, its name, only its categories.
    [Fact]
    public void APlace_NarrowsTheListToItsOwnCategories_WithABackLinkToTheMenu()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellMenuBoard));
        var cut = RenderPage(uri: "/settings?place=space");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-head")), Liveness);
        Assert.Equal("/me/feed?menu=1", cut.Find(".sgl-back").GetAttribute("href"));
        Assert.Equal(12, cut.FindAll(".sgl-row").Count);
        Assert.All(cut.FindAll(".sgl-row").Select(a => a.GetAttribute("href")!), href => Assert.StartsWith("/settings?place=space&active=", href));
        Assert.Empty(cut.FindAll(".sgl-heading"));                                       // the mark and the name above the list are its heading — no «Акаунт» group
    }

    [Fact]
    public void ForAnAdministrator_ThePlaceHasNoPaymentsAndNoTariffRow_AndTheTreeIsTheBoardsTen()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellMenuBoard));
        Services.AddSingleton<FlowOS.Web.Security.ISpaceOwnerGuard>(new FakeSpaceOwnerGuard(false));
        var cut = RenderPage(uri: "/settings?place=space");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-head")), Liveness);
        Assert.Equal(10, cut.FindAll(".sgl-row").Count);
        Assert.DoesNotContain(cut.FindAll(".sgl-row"), a => a.GetAttribute("href")!.EndsWith("=space-payments") || a.GetAttribute("href")!.EndsWith("=space-subscription"));
        Assert.Contains(cut.FindAll(".sgl-row"), a => a.GetAttribute("href")!.EndsWith("=space-access"));
    }

    [Fact]
    public void ThePlace_ShowsTheStateOnTheRight_AndOnlyWhereTheFactWasRead()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellMenuBoard));
        var facts = NSubstitute.Substitute.For<FlowOS.Web.Settings.ISpaceSettingsFactsClient>();
        facts.GetAsync(default, default, default, default).ReturnsForAnyArgs(new FlowOS.Web.Settings.SpaceSettingsFacts(Slug: "dykhannia", Disciplines: 4, PaymentsConnected: false));
        Services.AddSingleton(facts);
        var cut = RenderPage(uri: "/settings?place=space");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-head")), Liveness);
        var states = cut.FindAll(".sgl-state");
        Assert.Contains(states, s => s.TextContent == "/s/dykhannia");
        Assert.Contains(states, s => s.TextContent == "4");
        Assert.Single(cut.FindAll(".sgl-state--open"));
        Assert.Equal(4, states.Count);   // slug, disciplines, «не підключено», and the constant «типові» of the notifications row
    }

    [Fact]
    public void APlace_WithACategoryOpen_MarksThatRow_AndStaysInThePlace()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellMenuBoard));
        var cut = RenderPage(uri: "/settings?place=space&active=space-profile");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-row.is-active")), Liveness);
        Assert.Equal("/settings?place=space&active=space-profile", cut.Find(".sgl-row.is-active").GetAttribute("href"));
        Assert.Equal("/settings?place=space", cut.Find(".stg-back").GetAttribute("href"));    // «‹ Назад» on a phone goes back to the place's list, not past it
    }

    [Fact]
    public void APlace_IsIgnored_WhileTheMenuBoardIsOff()
    {
        var cut = RenderPage(uri: "/settings?place=space&active=space-profile");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sgl")), Liveness);
        Assert.Empty(cut.FindAll(".sgl-head"));
        Assert.NotEmpty(cut.FindAll(".sgl-heading"));                                    // the ordinary list, with its group headings, as before
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(
        string? activeQuery = null, string? uri = null)
    {
        // The unified page shows the sections of the ACTIVE facet; this suite is the Host one. Set at render
        // time, because reading a service locks the provider against the registrations the tests add.
        ViewAs(AppFacet.Host);
        var nav = Services.GetRequiredService<NavigationManager>();
        if (uri is not null)
            nav.NavigateTo(uri);
        else if (activeQuery is not null)
            nav.NavigateTo($"/settings?active={activeQuery}");

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, MakeAuthState())
            .AddChildContent<SettingsPage>());
    }

    private Task<AuthenticationState> MakeAuthState()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("tenant_id", _tenantId.Value.ToString()),
            new Claim("platform_actor_id", Guid.NewGuid().ToString()),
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

    // #5611 — one real entry so the ordinary-settings autosave test has a row to toggle.
    private sealed class OneEntryTaxonomyReader : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = "wood";
            return true;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => [new("Yoga", "wood")];
    }

    // #5611 — a StudioSettingsClient that records whether/what SetDisciplinesWelcomedAsync was called
    // with, so the autosave test can assert a save actually happened instead of only reading UI state.
    private sealed class SpyStudioSettingsClient(IReadOnlyList<string> disciplinesWelcomed) : IStudioSettingsClient
    {
        private IReadOnlyList<string> _disciplines = disciplinesWelcomed;

        public bool SetDisciplinesCalled { get; private set; }
        public IReadOnlyList<string>? LastSetDisciplines { get; private set; }

        public Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<StudioSettingsDto?>(new StudioSettingsDto(
                "Studio", null, null, null, null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false));

        public Task UpdateAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? telephone, string? googleBusinessProfileUrl, string timeZoneId, double? latitude, double? longitude, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetCancellationWindowHoursAsync(TenantId tenantId, int hours, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult<string?>("demo-studio");

        public Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(_disciplines);

        public Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
        {
            SetDisciplinesCalled = true;
            LastSetDisciplines = disciplines;
            _disciplines = disciplines;
            return Task.CompletedTask;
        }

        public Task<string> UploadLogoAsync(TenantId tenantId, string contentType, byte[] bytes, CancellationToken ct) => throw new NotSupportedException();
        public Task SetLogoAsync(TenantId tenantId, string? logoRef, CancellationToken ct) => throw new NotSupportedException();
        public Task SetBillingContactEmailAsync(TenantId tenantId, string? email, CancellationToken ct) => throw new NotSupportedException();
        public Task RenameAsync(TenantId tenantId, string name, CancellationToken ct) => throw new NotSupportedException();
        public Task SetAboutAsync(TenantId tenantId, string? about, CancellationToken ct) => throw new NotSupportedException();
        public Task SetAccentAsync(TenantId tenantId, string? hex, CancellationToken ct) => throw new NotSupportedException();
        public Task SetSocialLinkAsync(TenantId tenantId, SocialNetwork network, string? value, CancellationToken ct) => throw new NotSupportedException();
        public Task<StudioSettingsDto> AddGalleryItemAsync(TenantId tenantId, string contentType, Stream stream, long size, CancellationToken ct) => throw new NotSupportedException();
        public Task<StudioSettingsDto> RemoveGalleryItemAsync(TenantId tenantId, string itemRef, CancellationToken ct) => throw new NotSupportedException();
        public Task ChangeAddressAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? addressNote, double? latitude, double? longitude, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task ChangeDistrictAsync(TenantId tenantId, string actor, string? districtSlug, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StudioSettingsDto> ReorderGalleryAsync(TenantId tenantId, IReadOnlyList<string> order, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeStudioSettingsClient(IReadOnlyList<string>? disciplinesWelcomed = null) : IStudioSettingsClient
    {
        // An EMPTY list is what makes AdminDisciplineGateState report the hard gate active, so this is the
        // one knob that switches the fixture between a gated and an ungated host (#3978).
        private readonly IReadOnlyList<string> _disciplines = disciplinesWelcomed ?? ["Yoga"];

        public Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<StudioSettingsDto?>(new StudioSettingsDto(
                "Studio", null, null, null, null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false));

        public Task UpdateAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? telephone, string? googleBusinessProfileUrl, string timeZoneId, double? latitude, double? longitude, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetCancellationWindowHoursAsync(TenantId tenantId, int hours, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult<string?>("demo-studio");


        public Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(_disciplines);

        public Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<string> UploadLogoAsync(TenantId tenantId, string contentType, byte[] bytes, CancellationToken ct) => throw new NotSupportedException();
        public Task SetLogoAsync(TenantId tenantId, string? logoRef, CancellationToken ct) => throw new NotSupportedException();
        public Task SetBillingContactEmailAsync(TenantId tenantId, string? email, CancellationToken ct) => throw new NotSupportedException();
        public Task RenameAsync(TenantId tenantId, string name, CancellationToken ct) => throw new NotSupportedException();
        public Task SetAboutAsync(TenantId tenantId, string? about, CancellationToken ct) => throw new NotSupportedException();
        public Task SetAccentAsync(TenantId tenantId, string? hex, CancellationToken ct) => throw new NotSupportedException();
        public Task SetSocialLinkAsync(TenantId tenantId, SocialNetwork network, string? value, CancellationToken ct) => throw new NotSupportedException();
        public Task<StudioSettingsDto> AddGalleryItemAsync(TenantId tenantId, string contentType, Stream stream, long size, CancellationToken ct) => throw new NotSupportedException();
        public Task<StudioSettingsDto> RemoveGalleryItemAsync(TenantId tenantId, string itemRef, CancellationToken ct) => throw new NotSupportedException();
        public Task ChangeAddressAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? addressNote, double? latitude, double? longitude, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task ChangeDistrictAsync(TenantId tenantId, string actor, string? districtSlug, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StudioSettingsDto> ReorderGalleryAsync(TenantId tenantId, IReadOnlyList<string> order, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeMessengerAdminClient : IMessengerAdminClient
    {
        public Task<IReadOnlyList<MessengerPageStatusDto>> GetStatusAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<MessengerPageStatusDto>>(
            [
                new MessengerPageStatusDto(MessengerSurface.Facebook, "NotConnected", null),
                new MessengerPageStatusDto(MessengerSurface.Instagram, "NotConnected", null),
            ]);

        public Task<bool> DisconnectAsync(Guid tenantId, MessengerSurface surface, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // A studio-settings client whose GATE query (GetDisciplinesWelcomedAsync) blocks until released, so a
    // test can observe what the page renders WHILE that query is in flight — the exact window #2453's
    // crash lived in.
    private sealed class BlockingStudioSettingsClient : IStudioSettingsClient
    {
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int DisciplinesCalls { get; private set; }
        public int GetCalls { get; private set; }

        public void ReleaseGate() => _gate.TrySetResult();

        public Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<string?>("demo-studio");

        public async Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            DisciplinesCalls++;
            await _gate.Task;
            return ["Yoga"];
        }

        public Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            GetCalls++;
            return Task.FromResult<StudioSettingsDto?>(new StudioSettingsDto(
                "Studio", null, null, null, null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false));
        }

        public Task UpdateAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? telephone, string? googleBusinessProfileUrl, string timeZoneId, double? latitude, double? longitude, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetCancellationWindowHoursAsync(TenantId tenantId, int hours, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<string> UploadLogoAsync(TenantId tenantId, string contentType, byte[] bytes, CancellationToken ct) => throw new NotSupportedException();
        public Task SetLogoAsync(TenantId tenantId, string? logoRef, CancellationToken ct) => throw new NotSupportedException();
        public Task SetBillingContactEmailAsync(TenantId tenantId, string? email, CancellationToken ct) => throw new NotSupportedException();
        public Task RenameAsync(TenantId tenantId, string name, CancellationToken ct) => throw new NotSupportedException();
        public Task SetAboutAsync(TenantId tenantId, string? about, CancellationToken ct) => throw new NotSupportedException();
        public Task SetAccentAsync(TenantId tenantId, string? hex, CancellationToken ct) => throw new NotSupportedException();
        public Task SetSocialLinkAsync(TenantId tenantId, SocialNetwork network, string? value, CancellationToken ct) => throw new NotSupportedException();
        public Task<StudioSettingsDto> AddGalleryItemAsync(TenantId tenantId, string contentType, Stream stream, long size, CancellationToken ct) => throw new NotSupportedException();
        public Task<StudioSettingsDto> RemoveGalleryItemAsync(TenantId tenantId, string itemRef, CancellationToken ct) => throw new NotSupportedException();
        public Task ChangeAddressAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? addressNote, double? latitude, double? longitude, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task ChangeDistrictAsync(TenantId tenantId, string actor, string? districtSlug, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StudioSettingsDto> ReorderGalleryAsync(TenantId tenantId, IReadOnlyList<string> order, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeIntegrationsAdminClient : IIntegrationsAdminClient
    {
        private List<TenantIntegrationAdminItem> _items =
        [
            // Google · Social sign-in — connected and revocable.
            new("Google", "SocialLogin", "Active", DateTimeOffset.UtcNow, null, IsCapabilityEnabled: true, IsConfigured: true, CanRevoke: true, CanConnect: false),
            // Meta · Social sign-in — allowed but not connected, so no Disconnect action. NOT
            // Meta/Messaging: #5804 filters that row out entirely (its real connect surface is the
            // Messenger settings tab), so it never reaches IntegrationsSettingsBody's _items.
            new("Meta", "SocialLogin", "Inactive", null, null, IsCapabilityEnabled: true, IsConfigured: false, CanRevoke: false, CanConnect: true),
        ];

        public int RevokeCalls { get; private set; }
        public string? LastRevoked { get; private set; }

        public Task<IReadOnlyList<TenantIntegrationAdminItem>> GetStatusAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<TenantIntegrationAdminItem>>(_items);

        public Task<bool> RevokeAsync(TenantId tenantId, string provider, string capability, CancellationToken cancellationToken)
        {
            RevokeCalls++;
            LastRevoked = $"{provider}:{capability}";
            _items = _items
                .Select(i => i.Provider == provider && i.Capability == capability
                    ? i with { ConnectionStatus = "Inactive", CanRevoke = false }
                    : i)
                .ToList();
            return Task.FromResult(true);
        }
    }

    private sealed class FakeTelegramAdminClient : ITelegramAdminClient
    {
        public Task<TelegramBotStatusDto> GetStatusAsync(TenantId tenantId, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult(new TelegramBotStatusDto(IsConnected: false, BotUsername: null, WebhookUrl: null, Status: "Not connected"));

        public Task<ConnectTelegramBotResult> ConnectAsync(TenantId tenantId, string botToken, string webhookBaseUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<DisconnectTelegramBotResult> DisconnectAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string> IssueGroupLinkCodeAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<TelegramAnnouncementChannelDto>> ListAnnouncementChannelsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task RevokeAnnouncementChannelAsync(TenantId tenantId, TelegramAnnouncementChannelId channelId, PlatformActorId revokedByActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
