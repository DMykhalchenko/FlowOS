using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Components.Pages.Settings;
using FlowOS.Web.Settings;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #1890 — the practitioner settings surface (base + Дисципліни + Практика …), now the Teacher sections of the
// unified /settings tree (#6951). Covers category rendering/switching and the retired sub-route redirects.
public sealed class SettingsPageTeacherFacetTests : FlowOSTestContext
{
    private readonly Task<AuthenticationState> _authState;

    public SettingsPageTeacherFacetTests()
    {

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        _authState = Task.FromResult(new AuthenticationState(user));

        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient());
        // #3887 — SecuritySettingsBody now also injects IStudentClient (to prefill/propagate the shared
        // display name), which every render of this page pulls in regardless of category.
        Services.AddSingleton<FlowOS.Web.Student.IStudentClient>(new FakeStudentClient());
        // Default independent (no active studio collaboration) — most tests here don't care about the
        // #2184 conditional categories; StudioEmployed_HidesPaymentsAndSubscriptionCategories overrides.
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient(isIndependent: true));
        Services.AddSingleton<PractitionerGateState>();
        Services.AddSingleton<ShellGateState>();
        // "security" is the default category — SecuritySettingsBody needs both a UserManager (GetUserAsync
        // short-circuits to null so GetLoginsAsync/the store are never touched) and its own directly-injected
        // AuthenticationStateProvider (separate from the [CascadingParameter] every other page uses).
        Services.AddSingleton<UserManager<FlowOSUser>>(new FakeUserManager());
        Services.AddSingleton<AuthenticationStateProvider>(new FixedAuthStateProvider(_authState));
        // #3842 — and a scheme provider: the linked-account rows now ask whether each social provider is
        // configured before offering its link button. No schemes registered is the honest default here.
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
    }

    // #9134 — with Release.Shell.MenuBoard on, the role groups are buttons of «Меню»: the list holds «Акаунт» only, a role category opens by its address, and «‹ Назад» leads back to «Меню».
    private void MenuBoardOn() =>
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellMenuBoard));

    [Fact]
    public void MenuBoardOn_ARoleCategory_HasNoRow_OpensByItsAddress_AndGoesBackToTheMenu()
    {
        MenuBoardOn();
        var cut = RenderPage(activeQuery: "teach-disciplines");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dms-panel")));
        Assert.Equal("/me/feed?menu=1", cut.Find(".stg-back").GetAttribute("href"));
        Assert.Empty(cut.FindAll(".sgl-row[href='/settings?active=teach-disciplines']"));
    }

    [Fact]
    public void MenuBoardOn_TheListHoldsTheAccountRowsOnly()
    {
        MenuBoardOn();
        var cut = RenderPage(activeQuery: "teach-disciplines");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sgl")));
        Assert.Equal(["/settings?active=profile", "/settings?active=security", "/settings?active=privacy", "/me/whats-new", "/me/feedback"],
            cut.FindAll(".sgl-row").Select(r => r.GetAttribute("href")!).ToArray());
        Assert.Single(cut.FindAll(".sgl-heading"));
    }

    [Fact]
    public void MenuBoardOff_TheListKeepsTheRoleRows_AndBackGoesToTheList()
    {
        var cut = RenderPage(activeQuery: "teach-disciplines");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dms-panel")));
        Assert.Equal("/settings", cut.Find(".stg-back").GetAttribute("href"));
        Assert.NotEmpty(cut.FindAll(".sgl-row[href='/settings?active=teacher-bookings']"));         // the positive half of the two above
    }

    // D52-P9 (boards SettingsPlaceTeach, DeskSettingsPlaceTeach): the first row of «Викладання» is the gallery — the first three photos, how many there are, and the editor behind it.
    [Fact]
    public void TeachPlace_FirstRowIsTheGallery_WithTheFirstThreePhotos_TheCount_AndTheEditorRoute()
    {
        MenuBoardOn();
        var practitioners = Substitute.For<IPractitionerClient>();
        practitioners.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<PractitionerProfileDto?>(new PractitionerProfileDto(
                Guid.NewGuid(), call.Arg<PlatformActorId>().Value, "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], ["a", "b", "c", "d", "e"], null, null, new DateTimeOffset(2031, 3, 12, 0, 0, 0, TimeSpan.Zero))));
        Services.RemoveAll<IPractitionerClient>();
        Services.AddSingleton(practitioners);

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-row")));
        var first = cut.FindAll(".sgl-row")[0];
        Assert.Equal("/practitioner/profile/edit?active=gallery&from=settings", first.GetAttribute("href"));
        Assert.Equal(["/media/a", "/media/b", "/media/c"], first.QuerySelectorAll(".sgl-preview-img").Select(i => i.GetAttribute("src")!).ToArray());
        Assert.Equal("5", first.QuerySelector(".sgl-count")!.TextContent);
        Assert.Empty(cut.FindAll(".sgl-row").Skip(1).SelectMany(r => r.QuerySelectorAll(".sgl-preview")));   // only the gallery row carries a preview
    }

    // Zoom Z1 (#10373, boards SettingsPlaceTeach, DeskSettingsPlaceTeach): the row «Zoom» follows «Instagram» in «Викладання», and exists only with Release.Integrations.Zoom on.
    [Fact]
    public void TeachPlace_HasAZoomRowAfterInstagram_OnlyWithTheZoomFlagOn()
    {
        MenuBoardOn();
        Services.RemoveAll<FlowOS.Web.Integrations.IZoomClient>();
        Services.AddSingleton<FlowOS.Web.Integrations.IZoomClient>(new FakeZoomClient(enabled: true));

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-row")));
        var labels = cut.FindAll(".sgl-row").Select(r => r.TextContent.Trim()).ToList();
        var instagram = labels.FindIndex(l => l.StartsWith("Instagram", StringComparison.Ordinal));
        Assert.True(instagram >= 0, "the Instagram row is the positive half of this check: " + string.Join(" | ", labels));
        Assert.StartsWith("Zoom", labels[instagram + 1], StringComparison.Ordinal);
    }

    [Fact]
    public void TeachPlace_HasNoZoomRow_WithTheZoomFlagOff()
    {
        MenuBoardOn();

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-row")));
        var labels = cut.FindAll(".sgl-row").Select(r => r.TextContent.Trim()).ToList();
        Assert.Contains(labels, l => l.StartsWith("Instagram", StringComparison.Ordinal));
        Assert.DoesNotContain(labels, l => l.StartsWith("Zoom", StringComparison.Ordinal));
    }

    private static FlowOS.Web.SEO.TeacherVisibilityChecklist TeacherChecklist(params FlowOS.Web.SEO.VisibilityItem[] open) =>
        new([.. new[]
        {
            FlowOS.Web.SEO.VisibilityItem.Photo, FlowOS.Web.SEO.VisibilityItem.AboutMe, FlowOS.Web.SEO.VisibilityItem.Disciplines,
            FlowOS.Web.SEO.VisibilityItem.Contact, FlowOS.Web.SEO.VisibilityItem.ClassesInTwoWeeks, FlowOS.Web.SEO.VisibilityItem.PageAddress,
        }.Select(item => new FlowOS.Web.SEO.VisibilityItemState(item, !open.Contains(item), Count: item == FlowOS.Web.SEO.VisibilityItem.ClassesInTwoWeeks ? 24 : null))]);

    private void TeacherVisibilityIs(FlowOS.Web.Practitioner.TeacherVisibility? visibility)
    {
        var client = Substitute.For<FlowOS.Web.Practitioner.ITeacherVisibilityClient>();
        client.GetAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(visibility));
        Services.RemoveAll<FlowOS.Web.Practitioner.ITeacherVisibilityClient>();
        Services.AddSingleton(client);
    }

    // D52-V2a (boards SettingsPlaceTeach, VisibilityChecklistTeach): under the gallery, «Видимість у пошуку · 4 з 6 ›» with the new bookings of four weeks; no read, no row.
    [Fact]
    public void TeachPlace_ShowsTheVisibilityRowUnderTheGallery_WithTheCountAndTheNewBookings_AndNoneWhenNotRead()
    {
        MenuBoardOn();
        TeacherVisibilityIs(new(TeacherChecklist(FlowOS.Web.SEO.VisibilityItem.Contact, FlowOS.Web.SEO.VisibilityItem.PageAddress),
            new FlowOS.Web.Platform.FirstTouchSources([], [new FlowOS.Web.Platform.FirstTouchSourceRow(FlowOS.BuildingBlocks.Domain.Attribution.AttributionChannel.Organic, [0, 0, 3, 4])])));

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=sgl-action-visibility]")));
        var rows = cut.FindAll(".sgl-row");
        Assert.Equal("/practitioner/profile/edit?active=gallery&from=settings", rows[0].GetAttribute("href"));
        Assert.Equal("sgl-action-visibility", rows[1].GetAttribute("data-testid"));
        Assert.Contains("4", rows[1].QuerySelector(".sgl-value")!.TextContent);
        Assert.Contains("6", rows[1].QuerySelector(".sgl-value")!.TextContent);
        Assert.NotNull(rows[1].QuerySelector(".sgl-value--open"));
        Assert.Contains("7", rows[1].QuerySelector(".sgl-subline")!.TextContent);
    }

    [Fact]
    public void TeachPlace_WithoutAVisibilityRead_HasNoVisibilityRow()
    {
        MenuBoardOn();
        TeacherVisibilityIs(null);

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-row")));
        Assert.Empty(cut.FindAll("[data-testid=sgl-action-visibility]"));
    }

    [Fact]
    public void TeachPlace_TheVisibilitySheet_ListsSixItems_AndAKeyOpensThePlaceThatFixesIt()
    {
        MenuBoardOn();
        TeacherVisibilityIs(new(TeacherChecklist(FlowOS.Web.SEO.VisibilityItem.AboutMe, FlowOS.Web.SEO.VisibilityItem.Contact), null));
        var cut = RenderPage(uri: "/settings?place=teach");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=sgl-action-visibility]")));

        cut.FindComponent<FlowOS.Web.Components.Shared.SettingsGroupList>().Find("[data-testid=sgl-action-visibility]").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=visibility-sheet]")));

        Assert.Equal(6, cut.FindAll(".vcs-item").Count);
        Assert.Equal(2, cut.FindAll(".vcs-fix").Count);
        Assert.Empty(cut.FindAll("[data-item=Description]"));          // the teacher has no «Опис» and no map items
        Assert.Empty(cut.FindAll("[data-item=AddressOnMap]"));
        Assert.Contains("teacher", cut.Find("[data-testid=visibility-sheet] .vcs-intro").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=visibility-new-bookings]"));   // not read → not drawn

        cut.Find("[data-item=AboutMe] .vcs-fix").Click();

        Assert.EndsWith("/settings?active=profile", Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri);
    }

    [Fact]
    public void TeachPlace_WithoutPhotos_StillOpensWithTheGalleryRow_NoThumbsNoCount()
    {
        MenuBoardOn();
        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-row")));
        var first = cut.FindAll(".sgl-row")[0];
        Assert.Equal("/practitioner/profile/edit?active=gallery&from=settings", first.GetAttribute("href"));
        Assert.Empty(first.QuerySelectorAll(".sgl-preview"));
        Assert.Empty(first.QuerySelectorAll(".sgl-count"));
    }

    [Fact]
    public void NoActiveHardGate_DefaultsToSecurityCategory()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sgl")));
    }

    [Fact]
    public void DeepLink_ActiveDisciplines_OpensDisciplinesCategory()
    {
        var cut = RenderPage(activeQuery: "teach-disciplines");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dms-panel")));
    }

    // #5611 — outside the hard gate, the disciplines category autosaves like every other settings
    // row: no page-level save button, and a toggle commits directly (SetDisciplinesAsync only — no
    // ActivateProfileAsync, no navigation) with a quiet success confirmation.
    [Fact]
    public void DeepLink_ActiveDisciplines_OutsideHardGate_TogglingSavesInline_WithNoSaveRow()
    {
        var practitionerClient = new SpyPractitionerClient();
        Services.RemoveAll<IPractitionerClient>();
        Services.AddSingleton<IPractitionerClient>(practitionerClient);
        var nav = Services.GetRequiredService<NavigationManager>();

        var cut = RenderPage(activeQuery: "teach-disciplines");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dms-tag")));
        // #7150 — the personal-role settings pages render the tag cloud, not the checkbox list.
        Assert.Empty(cut.FindAll(".dms-row"));

        Assert.Empty(cut.FindAll(".settings-save-row"));

        cut.Find(".dms-tag").Click();

        cut.WaitForAssertion(() => Assert.True(practitionerClient.SetDisciplinesCalled));
        Assert.False(practitionerClient.ActivateProfileCalled);
        Assert.Contains("flow-inline-message-success", cut.Markup);
        // Still on the disciplines category — an inline save never navigates away.
        Assert.Contains("active=teach-disciplines", nav.Uri);
    }

    // #2184 — Платіжна система/Підписка are gated to independent practitioners; the unified tree shows them as two
    // categories, «Налаштування платежів» and «Підписка і тарифи» (teacher-payments / teacher-subscription).
    [Fact]
    public void Independent_ShowsThePaymentsAndSubscriptionCategories()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll(".sgl-row").Select(r => r.TextContent.Trim()).ToList();
            Assert.Contains("Payouts", rows);
            Assert.Contains("Plan", rows);
        });
        // «Інтеграції» merges Google Calendar and the public feed; the feed is the independent teacher's alone.
        cut.Find(".sgl-row[href='/settings?active=google-calendar']");
    }

    [Fact]
    public void StudioEmployed_HidesPaymentsSubscriptionAndPublicFeedCategories()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient(isIndependent: false));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sgl")));
        var rows = cut.FindAll(".sgl-row").Select(r => r.TextContent.Trim()).ToList();
        Assert.DoesNotContain("Payouts", rows);
        Assert.DoesNotContain("Plan", rows);
        Assert.Contains("Integrations", rows);
    }

    [Fact]
    public void DisciplinesCategory_BindsErrorAsExpression_NotLiteralString()
    {
        // Regression guard for the literal `Error="_error"` binding bug (would always render the
        // literal text "_error" instead of the field's value) — caught during #1890 review.
        // #5611 — the binding is now conditional on the hard gate (outside it, a rejection surfaces
        // via the row's own flow-inline-message instead of DisciplineMultiSelect's Error prop), so the
        // expression is `@(GateActive ? _error : null)` rather than the bare `@_error`. #6951 — the picker lives in
        // its own body now that the three per-facet pages became one tree.
        var markup = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "Settings", "TeacherDisciplinesSettingsBody.razor"));
        Assert.DoesNotContain("Error=\"_error\"", markup);
        Assert.Contains("Error=\"@(GateActive ? _error : null)\"", markup);
    }

    // #5601 — the disciplines TAB (the ring entry, not the picker's own field label) must say the
    // practitioner picks disciplines to TEACH, not the generic «Дисципліни» every role used to share —
    // see SettingsPageStudentFacetTests' twin asserting the LEARN wording. (The query-driven active category,
    // #3379, is guarded once, on the unified page, in that same file.)
    [Fact]
    public void DisciplinesTab_UsesTeachWording_NotTheGenericSharedKey()
    {
        Assert.Equal("Disciplines.SectionDisciplines.Teach", SettingsTree.Find(SettingsTree.TeachDisciplines)!.LabelKey);
    }

    // #7124 — the teacher's «Люди» tab is «Контакти»; the space lens keeps «Люди» (the student's is «Викладачі», #7118).
    [Fact]
    public void TeacherPeopleTab_IsContacts_WhileTheSpaceLensKeepsPeople()
    {
        Assert.Equal("Settings.Section.Contacts", SettingsTree.Find(SettingsTree.TeacherPeople)!.LabelKey);
        Assert.Equal("Settings.Section.Teachers", SettingsTree.Find(SettingsTree.StudentPeople)!.LabelKey);
        Assert.Equal("Settings.Section.People", SettingsTree.Find(SettingsTree.SpacePeople)!.LabelKey);
    }

    [Fact]
    public void OldDisciplinesRoute_RedirectsToDrumWithActiveDisciplines()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, _authState)
            .AddChildContent<DisciplinesSettingsPage>());

        cut.WaitForAssertion(() => Assert.EndsWith("/settings?active=teach-disciplines", nav.Uri));
    }

    // #6948 — «Довіра» left the settings tree for a private feed cell; the unified route sends an old
    // `?active=trust` link there instead of falling back to the first category.
    [Fact]
    public void RetiredTrustCategory_RedirectsToThePrivateFeedCell()
    {
        RenderPage("trust");

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/me/feed?group=trust", nav.Uri);
    }

    // #9444 layer 6b — «Ведучі» left the settings tree for its own page; an old `?active=facilitators` link lands there, the invite search with it.
    [Theory]
    [InlineData("facilitators", "/practitioner/instructors")]
    [InlineData("leaders", "/practitioner/instructors")]
    public void TheFacilitatorsCategory_RedirectsToThePageOfLeaders(string active, string route)
    {
        RenderPage(active);

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith(route, nav.Uri);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(string? activeQuery = null, string? uri = null)
    {
        // The unified page shows the sections of the ACTIVE facet; this suite is the Teacher one. Set at render
        // time, because reading a service locks the provider against the registrations the tests add.
        ViewAs(AppFacet.Teacher);
        var nav = Services.GetRequiredService<NavigationManager>();
        if (uri is not null)
            nav.NavigateTo(uri);
        else if (activeQuery is not null)
            nav.NavigateTo($"/settings?active={activeQuery}");

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, _authState)
            .AddChildContent<SettingsPage>());
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }

    private sealed class FakeStudentClient : FlowOS.Web.Student.IStudentClient
    {
        public Task<FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto?>(null);

        public Task<FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();


        public Task<IReadOnlyList<FlowOS.Web.Student.StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakePractitionerClient : IPractitionerClient
    {

        // #5129 — the owner-editable public handle. Not exercised here; the body only calls SetSlugAsync
        // when the value actually changed, so an untouched slug never reaches this.
        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(true);
        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<PractitionerProfileDto?>(new PractitionerProfileDto(
                Guid.NewGuid(), actorId.Value, "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow));

        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];

        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken ct) => throw new NotSupportedException();


        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId id, string? bio, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> ReorderGalleryAsync(PlatformActorId actorId, IReadOnlyList<string> itemRefs, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // #5611 — a real taxonomy entry to toggle, and records whether SetDisciplinesAsync/
    // ActivateProfileAsync were called, so the outside-hard-gate autosave test can assert a save
    // happened WITHOUT activating the profile (the hard-gate-only step).
    private sealed class SpyPractitionerClient : IPractitionerClient
    {
        public bool SetDisciplinesCalled { get; private set; }
        public bool ActivateProfileCalled { get; private set; }

        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(true);

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<PractitionerProfileDto?>(new PractitionerProfileDto(
                Guid.NewGuid(), actorId.Value, "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow));

        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken)
        {
            ActivateProfileCalled = true;
            throw new NotSupportedException("Outside the hard gate, activation must never be called.");
        }

        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken)
        {
            SetDisciplinesCalled = true;
            return Task.FromResult(new PractitionerProfileDto(
                profileId.Value, Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                disciplines.Select(d => new DisciplineDto(d.Name, d.Category, "wood")).ToList(),
                [], null, null, DateTimeOffset.UtcNow));
        }

        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [new("Yoga", "wood")];

        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken ct) => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId id, string? bio, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> ReorderGalleryAsync(PlatformActorId actorId, IReadOnlyList<string> itemRefs, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // #2184
    private sealed class FakeCollaborationClient(bool isIndependent) : ICollaborationClient
    {
        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(isIndependent);

        public Task<CollaborationDto> InviteAsync(
            TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CollaborationParty invitedBy, CancellationToken cancellationToken,
            Guid? targetStudioInstructorId = null)
            => throw new NotSupportedException();
        public Task<CollaborationDto> AcceptAsync(CollaborationId id, CollaborationParty acceptedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> DeclineAsync(CollaborationId id, CollaborationParty declinedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> WithdrawAsync(CollaborationId id, CollaborationParty withdrawnBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> PauseAsync(CollaborationId id, CollaborationParty pausedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> ResumeAsync(CollaborationId id, CollaborationParty resumedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<CollaborationDto> EndAsync(CollaborationId id, string reasonCode, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty endedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> GrantPorukaAsync(CollaborationId id, bool isEmergingTalent, CollaborationParty grantedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
