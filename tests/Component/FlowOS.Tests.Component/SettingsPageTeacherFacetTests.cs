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

    // #9134 — the role groups are buttons of «Меню»: the list holds «Акаунт» only, a role category opens by its address, and «‹ Назад» leads back to «Меню».
    [Fact]
    public void ARoleCategory_HasNoRow_OpensByItsAddress_AndGoesBackToTheMenu()
    {
        var cut = RenderPage(activeQuery: "teach-disciplines");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".tdb")));
        Assert.Equal("/me/feed?menu=1", cut.Find(".stg-back").GetAttribute("href"));
        Assert.Empty(cut.FindAll(".sgl-row[href='/settings?active=teach-disciplines']"));
    }

    [Fact]
    public void TheListHoldsTheAccountRowsOnly()
    {
        var cut = RenderPage(activeQuery: "teach-disciplines");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sgl")));
        Assert.Equal(["/settings?active=profile", "/settings?active=security", "/settings?active=privacy", "/me/whats-new", "/me/feedback"],
            cut.FindAll(".sgl-row").Select(r => r.GetAttribute("href")!).ToArray());
        Assert.Single(cut.FindAll(".sgl-heading"));
    }

    // D52-P9 (boards SettingsPlaceTeach, DeskSettingsPlaceTeach): the first row of «Викладання» is the gallery — the first three photos, how many there are, and the editor behind it.
    [Fact]
    public void TeachPlace_FirstRowIsTheGallery_WithTheFirstThreePhotos_TheCount_AndTheEditorRoute()
    {
        var practitioners = Substitute.For<IPractitionerClient>();
        practitioners.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<PractitionerProfileDto?>(new PractitionerProfileDto(
                Guid.NewGuid(), call.Arg<PlatformActorId>().Value, "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], ["a", "b", "c", "d", "e"], null, null, new DateTimeOffset(2031, 3, 12, 0, 0, 0, TimeSpan.Zero))));
        Services.RemoveAll<IPractitionerClient>();
        Services.AddSingleton(practitioners);

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-item")));
        var first = cut.FindAll(".sgl-item")[0];
        Assert.Equal("/practitioner/profile/edit?active=gallery&from=settings", first.GetAttribute("href"));
        Assert.Equal(["/media/a", "/media/b", "/media/c"], first.QuerySelectorAll(".sgl-preview-img").Select(i => i.GetAttribute("src")!).ToArray());
        Assert.Equal("5 photos", first.QuerySelector(".sgl-state-line")!.TextContent);
        Assert.Empty(cut.FindAll(".sgl-item").Skip(1).SelectMany(r => r.QuerySelectorAll(".sgl-preview")));   // only the gallery row carries a preview
    }

    // Zoom Z1 (#10373, boards SettingsPlaceTeach, DeskSettingsPlaceTeach): the row «Zoom» follows «Instagram» in «Викладання», and exists only with Release.Integrations.Zoom on.
    [Fact]
    public void TeachPlace_HasAZoomRowAfterInstagram_OnlyWithTheZoomFlagOn()
    {
        Services.RemoveAll<FlowOS.Web.Integrations.IZoomClient>();
        Services.AddSingleton<FlowOS.Web.Integrations.IZoomClient>(new FakeZoomClient(enabled: true));

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-item")));
        var labels = cut.FindAll(".sgl-name").Select(r => r.TextContent).ToList();
        var instagram = labels.FindIndex(l => l.StartsWith("Instagram", StringComparison.Ordinal));
        Assert.True(instagram >= 0, "the Instagram row is the positive half of this check: " + string.Join(" | ", labels));
        Assert.StartsWith("Zoom", labels[instagram + 1], StringComparison.Ordinal);
    }

    // #13976 (boards TeachAds, DeskTeachAds): «Конверсії реклами» stands between «Instagram» and «Zoom», and opens the sheet of the teacher's own connection.
    [Fact]
    public void TeachPlace_HasTheAdConversionsRowAfterInstagram_AndItOpensTheTeachersOwnSheet()
    {
        Services.RemoveAll<FlowOS.Web.Integrations.IZoomClient>();
        Services.AddSingleton<FlowOS.Web.Integrations.IZoomClient>(new FakeZoomClient(enabled: true));
        Services.RemoveAll<FlowOS.Web.Integrations.IAdsConversionsClient>();
        Services.AddSingleton<FlowOS.Web.Integrations.IAdsConversionsClient>(new FakeAdsConversionsClient(enabled: true));

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-item")));
        var labels = cut.FindAll(".sgl-name").Select(r => r.TextContent).ToList();
        var instagram = labels.FindIndex(l => l.StartsWith("Instagram", StringComparison.Ordinal));
        Assert.StartsWith("Ad conversions", labels[instagram + 1], StringComparison.Ordinal);
        Assert.StartsWith("Zoom", labels[instagram + 2], StringComparison.Ordinal);

        cut.FindAll(".sgl-item")[labels.FindIndex(l => l.StartsWith("Ad conversions", StringComparison.Ordinal))].Click();
        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find("[name=ads-token]"));
            Assert.Null(cut.FindComponent<FlowOS.Web.Components.Shared.Settings.AdsConversionsSheet>().Instance.Owner.Space);
        });
    }

    [Fact]
    public void TeachPlace_HasNoZoomRow_WithTheZoomFlagOff()
    {

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-item")));
        var labels = cut.FindAll(".sgl-name").Select(r => r.TextContent).ToList();
        Assert.Contains(labels, l => l.StartsWith("Instagram", StringComparison.Ordinal));
        Assert.DoesNotContain(labels, l => l.StartsWith("Zoom", StringComparison.Ordinal));
        Assert.DoesNotContain(labels, l => l.StartsWith("Ad conversions", StringComparison.Ordinal));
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
        TeacherVisibilityIs(new(TeacherChecklist(FlowOS.Web.SEO.VisibilityItem.Contact, FlowOS.Web.SEO.VisibilityItem.PageAddress),
            new FlowOS.Web.Platform.FirstTouchSources([], [new FlowOS.Web.Platform.FirstTouchSourceRow(FlowOS.BuildingBlocks.Domain.Attribution.AttributionChannel.Organic, [0, 0, 3, 4])])));

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=sgl-action-visibility]")));
        var rows = cut.FindAll(".sgl-item");
        Assert.Equal("/practitioner/profile/edit?active=gallery&from=settings", rows[0].GetAttribute("href"));
        Assert.Equal("sgl-action-visibility", rows[1].GetAttribute("data-testid"));
        Assert.Contains("4", rows[1].QuerySelector(".sgl-state-line")!.TextContent);
        Assert.Contains("6", rows[1].QuerySelector(".sgl-state-line")!.TextContent);
        Assert.NotNull(rows[1].QuerySelector(".sgl-state--open"));
        Assert.Contains("7", rows[1].QuerySelector(".sgl-state-line")!.TextContent);
    }

    [Fact]
    public void TeachPlace_WithoutAVisibilityRead_HasNoVisibilityRow()
    {
        TeacherVisibilityIs(null);

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-item")));
        Assert.Empty(cut.FindAll("[data-testid=sgl-action-visibility]"));
    }

    [Fact]
    public void TeachPlace_TheVisibilitySheet_ListsSixItems_AndAKeyOpensThePlaceThatFixesIt()
    {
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
    public void TeachPlace_TheOpenContactItem_LeadsToTheMessengerFieldOfTheProfile()
    {
        TeacherVisibilityIs(new(TeacherChecklist(FlowOS.Web.SEO.VisibilityItem.Contact), null));
        var cut = RenderPage(uri: "/settings?place=teach&open=visibility");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-item=Contact] .vcs-fix")));

        cut.Find("[data-item=Contact] .vcs-fix").Click();

        Assert.EndsWith("/settings?active=profile&open=contact", Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri);
        cut.WaitForAssertion(() => Assert.True(cut.FindComponent<FlowOS.Web.Components.Shared.Settings.PersonalInfoSettingsBody>().Instance.OpenContact));
    }

    // D52-P11 (#10630): «Профіль · N з 6 ›» on the teacher's card in «Меню» lands on `?place=teach&open=visibility` — the sheet is open on arrival, and closing it keeps it closed.
    [Fact]
    public async Task TeachPlace_OpenVisibility_OpensTheSheetOnArrival_AndClosingItKeepsItClosed()
    {
        TeacherVisibilityIs(new(TeacherChecklist(FlowOS.Web.SEO.VisibilityItem.AboutMe), null));

        var cut = RenderPage(uri: "/settings?place=teach&open=visibility");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=visibility-sheet]")));
        await cut.InvokeAsync(() => cut.FindComponent<FlowOS.Web.Components.Shared.Settings.VisibilityChecklistSheet>().Instance.OnClose.InvokeAsync());
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=visibility-sheet]")));
    }

    [Fact]
    public void TeachPlace_WithoutOpen_DoesNotOpenTheSheet()
    {
        TeacherVisibilityIs(new(TeacherChecklist(FlowOS.Web.SEO.VisibilityItem.AboutMe), null));

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=sgl-action-visibility]")));
        Assert.Empty(cut.FindAll("[data-testid=visibility-sheet]"));
    }

    // D52-P11 (#10630, board ProfileChecklistStudent): the student's card lands on `?place=learn&open=profile` — the student's checklist, «3 з 5», six items.
    [Fact]
    public void LearnPlace_OpenProfile_OpensTheStudentChecklist()
    {
        var checklist = FlowOS.Web.Profile.StudentProfileChecklist.For(new(HasPhoto: true, DisplayName: "Марія Бондар", Phone: "+380501112233", Email: null, Interests: 0, FollowsAnyone: false));
        var client = Substitute.For<FlowOS.Web.Profile.IStudentProfileChecklistClient>();
        client.GetAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<FlowOS.Web.Profile.StudentProfileChecklist?>(checklist));
        Services.RemoveAll<FlowOS.Web.Profile.IStudentProfileChecklistClient>();
        Services.AddSingleton(client);

        var cut = RenderPage(uri: "/settings?place=learn&open=profile");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=profile-checklist-sheet]")));
        Assert.Equal("3 of 5 done", cut.Find("[data-testid=profile-checklist-progress]").TextContent.Trim());
        Assert.Equal(6, cut.FindAll(".pcs-item").Count);
        Assert.Empty(cut.FindAll("[data-testid=profile-checklist-hide]"));   // the settings page cannot hide the reminder; that is the «Потребує дії» row's
    }

    // #12019: «Додати ›» links to a category of this same page (`/settings?active=profile`); the query-only navigation must close the checklist, or it stays over the
    // category it opened and the press looks dead (staging, 03.12).
    [Fact]
    public async Task LearnPlace_AFixLinkToACategory_ClosesTheChecklist()
    {
        var checklist = FlowOS.Web.Profile.StudentProfileChecklist.For(new(HasPhoto: false, DisplayName: "Марія Бондар", Phone: "+380501112233", Email: "maria@example.com", Interests: 0, FollowsAnyone: false));
        var client = Substitute.For<FlowOS.Web.Profile.IStudentProfileChecklistClient>();
        client.GetAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<FlowOS.Web.Profile.StudentProfileChecklist?>(checklist));
        Services.RemoveAll<FlowOS.Web.Profile.IStudentProfileChecklistClient>();
        Services.AddSingleton(client);

        var cut = RenderPage(uri: "/settings?place=learn&open=profile");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=profile-checklist-sheet]")));
        var fix = cut.Find("[data-item=Photo] .pcs-fix").GetAttribute("href")!;

        await cut.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(fix));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=profile-checklist-sheet]")));
    }

    // D52-P11 (#10630, layer 2): opened from the reminder row in «Потребує дії» (`from=actual`), the checklist offers «Більше не нагадувати», and pressing it keeps the
    // student's reminder hidden for good, against the person, and closes the sheet.
    [Fact]
    public async Task LearnPlace_OpenedFromTheReminder_HidesTheStudentReminderForGood()
    {
        var checklist = FlowOS.Web.Profile.StudentProfileChecklist.For(new(HasPhoto: true, DisplayName: "Марія Бондар", Phone: "+380501112233", Email: null, Interests: 0, FollowsAnyone: false));
        var client = Substitute.For<FlowOS.Web.Profile.IStudentProfileChecklistClient>();
        client.GetAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<FlowOS.Web.Profile.StudentProfileChecklist?>(checklist));
        Services.RemoveAll<FlowOS.Web.Profile.IStudentProfileChecklistClient>();
        Services.AddSingleton(client);
        var reminders = Substitute.For<FlowOS.Web.Profile.IProfileReminderClient>();
        Services.RemoveAll<FlowOS.Web.Profile.IProfileReminderClient>();
        Services.AddSingleton(reminders);

        var cut = RenderPage(uri: "/settings?place=learn&open=profile&from=actual");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=profile-checklist-hide]")));
        await cut.InvokeAsync(() => cut.FindComponent<FlowOS.Web.Components.Shared.Settings.ProfileChecklistSheet>().Instance.OnHideReminder!.Value.InvokeAsync());

        await reminders.Received(1).HideAsync(Arg.Any<PlatformActorId>(),
            Arg.Is<FlowOS.Web.Profile.ProfileReminder>(r => r.Role == FlowOS.Web.Profile.ProfileReminderRole.Student), Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=profile-checklist-sheet]")));
    }

    [Theory]
    [InlineData("/settings?place=teach&open=visibility&from=actual", true)]
    [InlineData("/settings?place=teach&open=visibility", false)]
    public void TeachPlace_OffersToStopReminding_OnlyWhenOpenedFromTheReminder(string uri, bool offered)
    {
        TeacherVisibilityIs(new FlowOS.Web.Practitioner.TeacherVisibility(TeacherChecklist(FlowOS.Web.SEO.VisibilityItem.Contact), null));

        var cut = RenderPage(uri: uri);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=visibility-sheet]")));
        Assert.Equal(offered, cut.FindAll("[data-testid=visibility-hide-reminder]").Count == 1);
    }

    [Fact]
    public void TeachPlace_WithoutPhotos_StillOpensWithTheGalleryRow_NoThumbsNoCount()
    {
        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sgl-item")));
        var first = cut.FindAll(".sgl-item")[0];
        Assert.Equal("/practitioner/profile/edit?active=gallery&from=settings", first.GetAttribute("href"));
        Assert.Empty(first.QuerySelectorAll(".sgl-preview"));
        Assert.Empty(first.QuerySelectorAll(".sgl-state-line"));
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
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".tdb")));
    }

    // #2184 — Платіжна система/Підписка are gated to independent practitioners; the unified tree shows them as two
    // categories, «Налаштування платежів» and «Підписка і тарифи» (teacher-payments / teacher-subscription).
    // #13632 (board SettingsPlaceTeach): the second line of a card is a measured state — and nothing where nothing was read.
    [Fact]
    public void TeachPlace_TheCardsSayWhatIsConnected_AndNothingWhereNothingWasRead()
    {
        var facts = NSubstitute.Substitute.For<FlowOS.Web.Settings.ITeacherSettingsFactsClient>();
        facts.GetAsync(default, default, default!, default).ReturnsForAnyArgs(new FlowOS.Web.Settings.TeacherSettingsFacts(CalendarConnected: true, FeedOn: false));
        Services.AddSingleton(facts);

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.Equal(["Page", "Classes", "Money", "Connections"], cut.FindAll(".sgl-group-name").Select(h => h.TextContent).ToArray()));
        string? StateOf(string name) => cut.FindAll(".sgl-item").Single(i => i.QuerySelector(".sgl-name")!.TextContent == name).QuerySelector(".sgl-state-line")?.TextContent;
        Assert.Equal("connected", StateOf("Google Calendar"));
        Assert.Null(StateOf("Instagram"));   // not read: the row claims nothing
        Assert.Equal("what you teach", StateOf("Directions"));
    }

    // #10874 (board SettingsPlaceTeach): the teacher copies the link of their own page for a bio; the row says so.
    [Fact]
    public void TeachPlace_TheBioLinkRow_CopiesTheTeachersPage_WithItsMark()
    {
        var facts = NSubstitute.Substitute.For<FlowOS.Web.Settings.ITeacherSettingsFactsClient>();
        facts.GetAsync(default, default, default!, default).ReturnsForAnyArgs(new FlowOS.Web.Settings.TeacherSettingsFacts(PageSlug: "olena-koval"));
        Services.AddSingleton(facts);
        var share = JSInterop.SetupModule(call => call.Arguments.Any(a => a is string s && s.Contains("share", StringComparison.Ordinal)));
        share.Setup<bool>("copyText", _ => true).SetResult(true);

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.Equal("/p/olena-koval", cut.Find("[data-testid=sgl-action-bio-link] .sgl-state-line").TextContent.Trim()));
        Assert.Equal("Copy", cut.Find("[data-testid=sgl-action-bio-link] .sgl-copy").TextContent);

        cut.Find("[data-testid=sgl-action-bio-link]").Click();

        cut.WaitForAssertion(() => Assert.Equal("Copied", cut.Find("[data-testid=sgl-action-bio-link] .sgl-copy").TextContent));
        Assert.Equal("http://localhost/p/olena-koval?utm_source=link&utm_medium=flowos", share.Invocations["copyText"].Single().Arguments[0]);
        cut.WaitForAssertion(() => Assert.Equal("Copy", cut.Find("[data-testid=sgl-action-bio-link] .sgl-copy").TextContent), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Independent_ShowsThePaymentsAndSubscriptionCategories()
    {
        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll(".sgl-name").Select(r => r.TextContent).ToList();
            Assert.Contains("Payouts", rows);
            Assert.Contains("Plan", rows);
        });
    }

    [Fact]
    public void StudioEmployed_HidesPaymentsSubscriptionAndPublicFeedCategories()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient(isIndependent: false));

        var cut = RenderPage(uri: "/settings?place=teach");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sgl")));
        var rows = cut.FindAll(".sgl-name").Select(r => r.TextContent).ToList();
        Assert.DoesNotContain("Payouts", rows);
        Assert.DoesNotContain("Plan", rows);
        Assert.Contains("Google Calendar", rows);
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
