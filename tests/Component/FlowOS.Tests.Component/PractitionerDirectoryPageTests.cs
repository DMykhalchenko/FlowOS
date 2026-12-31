using System.Globalization;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Platform;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #3599 — the public practitioner directory. Assertions are structural (selectors, hrefs, the
// pageSize the page actually asked for) rather than copy-based: the test assembly carries no resx,
// so IStringLocalizer echoes the key, and asserting on echoed keys would test the localizer.
public sealed class PractitionerDirectoryPageTests : FlowOSTestContext
{
    private readonly FakeDiscoverClient _discover = new();
    // #3610 — defaults to a non-empty ready state so tests that don't care about Studios (most of the
    // pre-existing Practitioners suite) don't collide with its own empty/error notes and keys. Tests
    // that DO care about Studios override Items/Throws explicitly.
    private readonly FakeStudioDirectoryClient _studios = new()
    {
        Items = [new StudioDirectoryListItemDto("Unrelated Studio", "unrelated-studio", null)],
    };
    private readonly FakePersonAvatarClient _avatars = new();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    // #3610 — the Studios section reuses the same `.pd-row` class as Practitioners (same row shape by
    // design), so a plain `.pd-row` count now includes both sections. Every PRE-#3610 assertion means
    // "practitioner rows" specifically; this scopes to that.
    private static IReadOnlyList<AngleSharp.Dom.IElement> PractitionerRows(IRenderedComponent<PractitionerDirectoryPage> cut) =>
        [.. cut.FindAll(".cc--person")];

    // #4966 — the supply-side strip is a `.pd-key` that sits OUTSIDE both sections and renders in every
    // state, including both empty ones (spec → Supply-side entry). Every pre-#4966 `.pd-key` assertion
    // means "a key offered to the VISITOR about these results", which is a different key in a different
    // place; four of them broke on the raw count. Same scoping shape as PractitionerRows above.
    private static IReadOnlyList<AngleSharp.Dom.IElement> ResultKeys(IRenderedComponent<PractitionerDirectoryPage> cut) =>
        [.. cut.FindAll(".pd-key").Where(e => e.Closest(".pd-forprac") is null)];

    // #7574 — the page opens on «Усі» now. The suite below was written when the default cell was Викладачі, and nearly all of
    // it is about that cell, so a test that names no feed is pointed at it here; one that names a feed (or none, on
    // purpose, through RenderAll) keeps what it asked for.
    private IRenderedComponent<PractitionerDirectoryPage> RenderPage()
    {
        if (!Navigation.Uri.Contains("/practitioners", StringComparison.Ordinal))
            Navigation.NavigateTo("/practitioners?feed=teachers");
        else if (!Navigation.Uri.Contains("feed=", StringComparison.Ordinal))
            Navigation.NavigateTo(Navigation.GetUriWithQueryParameter("feed", "teachers"));
        return Render<PractitionerDirectoryPage>();
    }

    // #13877 — the circuit used to start from nothing: skeleton over the prerendered list, then the same list again.
    [Fact]
    public async Task TheCircuit_DrawsWhatThePrerenderRead_AndReadsNothingAgain()
    {
        _discover.Results = [Result("Олена Коваль", "olena")];
        var state = AddBunitPersistentComponentState();
        Navigation.NavigateTo("/practitioners?feed=teachers");
        AttachRequest(new DefaultHttpContext());
        var prerendered = Render<PractitionerDirectoryPage>();
        Assert.Single(PractitionerRows(prerendered));
        state.TriggerOnPersisting();
        var searches = _discover.Searches;

        await DisposeComponentsAsync();
        AttachRequest(null!);
        var cut = Render<PractitionerDirectoryPage>();

        Assert.Equal(1, cut.RenderCount);
        Assert.Single(PractitionerRows(cut));
        Assert.Empty(cut.FindAll(".pd-skel"));
        Assert.Equal(searches, _discover.Searches);
    }

    private IRenderedComponent<PractitionerDirectoryPage> RenderAll()
    {
        Navigation.NavigateTo("/practitioners");
        return Render<PractitionerDirectoryPage>();
    }

    public PractitionerDirectoryPageTests()
    {
        Services.AddSingleton<IDisciplineTaxonomyReader>(new StubTaxonomyReader());
        Services.AddSingleton<IDiscoverClient>(_discover);
        Services.AddSingleton<IPublicStudioDirectoryClient>(_studios);
        Services.AddSingleton<IPersonAvatarClient>(_avatars);
        Services.AddScoped<IDirectoryReader, DirectoryReader>();
        Services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader>(
            FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCatalogueReader.FromJson(AmenityCatalogue));
    }

    private string Seek(string key) => Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>()[key].Value;

    // D52-X63y (2) (#12375, board PractitionersPhoneSeek): the request ends the list and stands in place of the empty words, only while «Шукаю» is on.
    private void SeekOn() => Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
        new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeek));

    [Fact]
    public void TheList_EndsWithTheRequest_OnlyWhileSeekIsOn()
    {
        SeekOn();
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("/шукаю", Uri.UnescapeDataString(cut.Find(".pd-seek a").GetAttribute("href")!)));
        Assert.Contains(Seek("Directory.Seek.Question"), cut.Find(".pd-seek").TextContent);
    }

    [Fact]
    public void WithSeekOff_TheListHasNoRequest()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(PractitionerRows(cut)));
        Assert.DoesNotContain(Seek("Directory.Seek.Question"), cut.Markup);
        Assert.Empty(cut.FindAll(".pd-seek"));
    }

    [Fact]
    public void AnEmptyFilteredResult_OffersTheRequest_AndKeepsTheWayBack()
    {
        SeekOn();
        Navigation.NavigateTo("/practitioners?feed=teachers&q=nothing-like-this");
        _discover.Results = [];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains(Seek("Directory.Seek.Empty"), cut.Find(".pd-note").TextContent));
        Assert.Equal("/шукаю", Uri.UnescapeDataString(cut.Find(".pd-note a").GetAttribute("href")!));
        Assert.Single(ResultKeys(cut));
        Assert.Empty(cut.FindAll(".pd-seek"));
    }

    private const string AmenityCatalogue = """
        { "version": "v1",
          "directions": [ { "key": "movement-body", "nameUk": "Рух і тіло", "nameEn": "Movement & Body", "families": [] } ],
          "disciplines": [ { "name": "Vinyasa", "element": "Wood", "direction": "movement-body" } ],
          "groups": [
            { "key": "safety", "kind": "Amenity", "nameUk": "Світло й безпека", "nameEn": "Light and safety" },
            { "key": "comfort", "kind": "Amenity", "nameUk": "Зручності", "nameEn": "Comfort" } ],
          "entries": [
            { "key": "power.generator", "kind": "Amenity", "group": "safety", "nameUk": "Генератор", "nameEn": "Generator", "pinned": 1 },
            { "key": "comfort.shower", "kind": "Amenity", "group": "comfort", "nameUk": "Душ", "nameEn": "Shower", "pinned": 2 },
            { "key": "comfort.lockers", "kind": "Amenity", "group": "comfort", "nameUk": "Шафки", "nameEn": "Lockers", "synonyms": ["сейф", "для речей"] },
            { "key": "comfort.towels", "kind": "Amenity", "group": "comfort", "nameUk": "Рушники", "nameEn": "Towels" } ] }
        """;

    // ── #7666 / D48-A7 — the amenity filter of the spaces feed ──

    // The page names an amenity by the viewer's culture; the test host's culture is not what the assertions
    // are about, so a name is spelled by the same rule the page uses.
    private static string N(string uk, string en) =>
        System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk" ? uk : en;

    [Fact]
    public void SpacesFeed_ShowsOnlyThePinnedTop_AndAKeyToTheRest()
    {
        Navigation.NavigateTo("/practitioners?feed=studios");

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var pills = cut.FindAll(".pd-cond-pill");
            Assert.Equal([N("Генератор", "Generator"), N("Душ", "Shower")], pills.Select(p => p.TextContent.Trim()));
            Assert.All(pills, p => Assert.Equal("false", p.GetAttribute("aria-pressed")));
            Assert.Single(cut.FindAll(".pd-cond-all"));
            // Control: the groups are not drawn in the bar — they live in the sheet, which is closed.
            Assert.Empty(cut.FindAll(".pd-cond-group"));
        });
    }

    [Fact]
    public void SpacesFeed_AChosenConditionOutsideTheTop_StaysInTheBar()
    {
        Navigation.NavigateTo("/practitioners?feed=studios&conditions=comfort.lockers");

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var pills = cut.FindAll(".pd-cond-pill");
            Assert.Equal([N("Генератор", "Generator"), N("Душ", "Shower"), N("Шафки", "Lockers")], pills.Select(p => p.TextContent.Trim()));
            Assert.Equal("true", pills[2].GetAttribute("aria-pressed"));
            Assert.Equal("false", pills[0].GetAttribute("aria-pressed"));
        });
    }

    [Fact]
    public void AllAmenities_OpensASheetWithEveryEntryInItsGroup_AndSearchMatchesNameAndSynonyms()
    {
        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-cond-all")));

        cut.Find(".pd-cond-all").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll(".pd-cond-group").Count);
            Assert.Equal(4, cut.FindAll(".pd-cond-sheet .pd-cond-pill").Count);
        });

        cut.Find(".pd-cond-search").Input("сейф");
        cut.WaitForAssertion(() =>
            Assert.Equal([N("Шафки", "Lockers")], cut.FindAll(".pd-cond-sheet .pd-cond-pill").Select(p => p.TextContent.Trim())));

        cut.Find(".pd-cond-search").Input("lockers");
        cut.WaitForAssertion(() =>
            Assert.Equal([N("Шафки", "Lockers")], cut.FindAll(".pd-cond-sheet .pd-cond-pill").Select(p => p.TextContent.Trim())));

        cut.Find(".pd-cond-search").Input("nothing like it");
        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".pd-cond-sheet .pd-cond-pill"));
            Assert.Single(cut.FindAll(".pd-cond-nomatch"));
        });
    }

    [Fact]
    public void AllAmenities_TogglingInTheSheet_ChoosesTheKey_AndTheSheetStaysOpen()
    {
        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-cond-all")));
        cut.Find(".pd-cond-all").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-cond-sheet")));

        cut.FindAll(".pd-cond-sheet .pd-cond-pill").First(p => p.TextContent.Trim() == N("Рушники", "Towels")).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("conditions=comfort.towels", Navigation.Uri);
            Assert.NotEmpty(cut.FindAll(".pd-cond-sheet"));
        });
    }

    [Fact]
    public void SpacesFeed_AConditionsParameter_IsPassedToTheClient_AndMarksThePillPressed()
    {
        Navigation.NavigateTo("/practitioners?feed=studios&conditions=power.generator,comfort.shower");

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["power.generator", "comfort.shower"], _studios.LastAmenityKeys);
            Assert.All(cut.FindAll(".pd-cond-pill"), p => Assert.Equal("true", p.GetAttribute("aria-pressed")));
        });
    }

    [Fact]
    public void ADirection_NarrowsTheTeachers_AndTheSpaces_ByItsDisciplines()
    {
        Navigation.NavigateTo("/practitioners?dir=movement-body");

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["Vinyasa"], _discover.LastDisciplines);
            Assert.Equal(["Vinyasa"], _studios.LastDisciplineNames);
        });
    }

    [Fact]
    public void AnUnknownDirection_IsDropped_AndNarrowsNothing()
    {
        Navigation.NavigateTo("/practitioners?dir=nonsense");

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.Null(_discover.LastDisciplines);
            Assert.Null(_studios.LastDisciplineNames);
        });
    }

    [Fact]
    public void SpacesFeed_AnUnknownConditionKey_IsDropped_NotPassedOn()
    {
        Navigation.NavigateTo("/practitioners?feed=studios&conditions=power.generator,power.nuclear");

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            // Control: the known key did arrive, so the unknown one's absence is the filter's doing.
            Assert.Equal(["power.generator"], _studios.LastAmenityKeys);
        });
    }

    [Fact]
    public void SpacesFeed_NoMatchOnAConditionFilter_SaysSoAndOffersToClear()
    {
        _studios.Items = [];
        Navigation.NavigateTo("/practitioners?feed=studios&conditions=power.generator");

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".pd-note"));
            Assert.Contains(cut.FindAll(".pd-key"), k => k.Closest(".pd-forprac") is null);
        });
    }

    [Fact]
    public void TeachersFeed_HasNoAmenityFilter()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            // Control: the page rendered its own filter, so «no amenity filter» is about this feed.
            Assert.NotEmpty(cut.FindAll(".pd-filterbar"));
            Assert.Empty(cut.FindAll(".pd-cond"));
        });
    }

    [Fact]
    public void Results_RenderOneRowPerPractitioner_LinkingToThePublicProfile()
    {
        _discover.Results =
        [
            Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood")),
            Result("Andriy Bondar", "andriy-bondar", ("Qigong", "Fire")),
        ];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, PractitionerRows(cut).Count));
        Assert.Equal("/p/olena-kravets", PractitionerRows(cut)[0].QuerySelector("a.cc-cover")!.GetAttribute("href"));
        Assert.Equal("/p/andriy-bondar", PractitionerRows(cut)[1].QuerySelector("a.cc-cover")!.GetAttribute("href"));
    }

    // #5489 — the owner retired the VISIBLE count («6 викладачів» does not earn the top of the page),
    // but not the ANNOUNCEMENT: a sighted visitor watches rows change under a filter, while for a
    // screen-reader user that change is otherwise silent. Both halves are asserted here because each
    // one alone is satisfied by the wrong outcome — "`.pd-count` exists" passes if it is visible again,
    // and "`.pd-count` is not visible" passes if it was deleted outright, which is the accessibility
    // regression this element exists to prevent. #4965's window-honest wording is what gets announced.
    [Fact]
    public void ResultCount_IsAnnouncedToScreenReaders_ButNotSeen()
    {
        _discover.Results =
        [
            Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood")),
            Result("Andriy Bondar", "andriy-bondar", ("Qigong", "Fire")),
        ];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, PractitionerRows(cut).Count));

        var count = cut.Find(".pd-count");
        Assert.Contains("sr-only", count.ClassList);
        Assert.Equal("polite", count.GetAttribute("aria-live"));
        Assert.Contains("2", count.TextContent);
    }

    // #5455 — the row's own avatar, resolved through IPersonAvatarClient by actor id (the same seam
    // PractitionerPublicProfilePage already uses), never a query per row. Two practitioners in the
    // same render, one per direction (same shape as StudioPublicHomePageTests'
    // TeacherAvatar_WithAnAvatarUrl_RendersThePhoto_WithoutOneRendersTheInitial), so neither branch
    // can pass by a fixture that happens to render both. FlowAvatar's photo variant is an SVG
    // <image href="…">, never an HTML <img src="…"> (component-canon §7 / FlowAvatar spec).
    [Fact]
    public void RowAvatar_WithAnAvatar_RendersThePhoto_WithoutOneRendersTheInitial()
    {
        var withAvatar = Guid.NewGuid();
        var withoutAvatar = Guid.NewGuid();
        _avatars.Faces[withAvatar] = "p.avatar123";
        _discover.Results =
        [
            Result("Olena Kravets", "olena-kravets", withAvatar, ("Vinyasa", "Wood")),
            Result("Andriy Bondar", "andriy-bondar", withoutAvatar, ("Qigong", "Fire")),
        ];

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var slots = cut.FindAll(".cc--person .cc-av").ToList();
            Assert.Equal(2, slots.Count);

            var photoSlot = slots[0];
            var img = photoSlot.QuerySelector("image");
            Assert.NotNull(img);
            Assert.Equal("/media/p.avatar123?variant=thumbnail&r=2", img!.GetAttribute("href"));
            Assert.Null(photoSlot.QuerySelector("text"));

            var initialSlot = slots[1];
            Assert.Null(initialSlot.QuerySelector("image"));
            Assert.Equal("A", initialSlot.QuerySelector("text")!.TextContent);
        });
    }

    // #3757 — the catalog was the one public-surface page with no sharing tags at all: a link to
    // /practitioners degraded silently to whatever a social platform scraped from <title>/description.
    // <HeadContent> only shows up in rendered markup alongside a <HeadOutlet> (same technique
    // PublicContentPageTests uses for its SEO meta assertions).
    [Fact]
    public void Head_CarriesFullSharingTagSet()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = Render(builder =>
        {
            builder.OpenComponent<HeadOutlet>(0);
            builder.CloseComponent();
            builder.OpenComponent<PractitionerDirectoryPage>(1);
            builder.CloseComponent();
        });

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll("meta[property='og:title']"));
            Assert.Single(cut.FindAll("meta[property='og:description']"));
            Assert.Single(cut.FindAll("meta[property='og:url']"));
            Assert.Equal("website", cut.Find("meta[property='og:type']").GetAttribute("content"));
            Assert.Equal("summary_large_image", cut.Find("meta[name='twitter:card']").GetAttribute("content"));
            Assert.Single(cut.FindAll("meta[name='twitter:title']"));
            Assert.Single(cut.FindAll("meta[name='twitter:description']"));
            // #9979 — the one public page that shared with no picture.
            Assert.EndsWith("/brand/og-default.png", cut.Find("meta[property='og:image']").GetAttribute("content"));
            Assert.Equal(cut.Find("meta[property='og:image']").GetAttribute("content"), cut.Find("meta[name='twitter:image']").GetAttribute("content"));
        });
    }

    // #7574 — the card names a teacher's disciplines on one line under the name, as plain words: no tag per discipline, so no
    // element colour is drawn there (the filter keeps its own dot). Capped at four so the head stays a head.
    [Fact]
    public void CardDisciplineLine_NamesAtMostFour_JoinedByMiddleDots_AndCountsTheRest()
    {
        var six = Enumerable.Range(1, 6).Select(i => ($"Discipline{i}", "Wood")).ToArray();
        _discover.Results = [Result("Olena Kravets", "olena-kravets", six)];

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var line = cut.Find(".cc--person .cc-line").TextContent;
            Assert.Equal("Discipline1 · Discipline2 · Discipline3 · Discipline4 · +2", line);
            Assert.Empty(cut.FindAll(".cc--person [class*='disc--']"));
        });
    }

    // #4118 — the discipline filter migrated onto DisciplineMultiSelect (native checkbox rows), so the
    // aria-pressed-string regression class this test used to guard cannot recur here (checkboxes use
    // the DOM `checked` property, not aria-pressed). The same regression class is still guarded for the
    // one remaining button-chip surface — see SelectedLocationChip_ClickedAgain_Clears below, which
    // asserts the identical literal `aria-pressed="true"` string for the location chip.
    [Fact]
    public void SelectedDisciplineRow_IsChecked_AndUnselectedRowIsNot()
    {
        _discover.Results = [];

        Navigation.NavigateTo("/practitioners?disciplines=Vinyasa");
        var cut = RenderPage();

        cut.Find(".dms-trigger").Click();
        // Stub taxonomy order: Vinyasa, Flow, Qigong.
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".dms-row").Count));
        var rows = cut.FindAll(".dms-row").ToList();

        Assert.True(rows[0].QuerySelector("input")!.HasAttribute("checked"));   // Vinyasa
        Assert.False(rows[1].QuerySelector("input")!.HasAttribute("checked"));  // Flow
    }

    // ── supply-side entry (#4966) ────────────────────────────────────────────────────────────────
    //
    // The href is asserted whole, including the source marker, because the marker IS the deliverable:
    // a link that works but arrives unattributed leaves the funnel unmeasurable, which is the thing
    // this task was filed to fix. Structural, not copy-based — the test assembly carries no resx.
    [Fact]
    public void SupplyEntry_LinksToRegisterModeCarryingTheTeachIntent()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-forprac")));
        Assert.Equal(
            "/account/sign-in?intent=teach",
            cut.Find(".pd-forprac a").GetAttribute("href"));
    }

    // It must NOT point at /account/register: that route forwards a fixed allow-list of query
    // parameters and then replace-navigates, so `source` would be dropped before analytics saw it and
    // the funnel would read as zero rather than as broken. Asserted rather than commented, because the
    // tempting "fix" for a reader who finds the URL ugly is exactly that substitution.
    [Fact]
    public void SupplyEntry_DoesNotRouteThroughTheParameterDroppingRedirect()
    {
        _discover.Results = [];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-forprac")));
        Assert.DoesNotContain("/account/register", cut.Find(".pd-forprac a").GetAttribute("href"));
    }

    // The empty-unfiltered state is the one a visitor cannot fix and a practitioner can, so it is where
    // this affordance matters most — and it is also the state whose pre-#4966 test asserted that NOTHING
    // is offered. Both remain true, of different audiences: no result key, one supply key.
    [Fact]
    public void SupplyEntry_RendersEvenWhenTheCatalogIsEmpty()
    {
        _discover.Results = [];
        _studios.Items = [];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-forprac")));
        Assert.Empty(ResultKeys(cut));
    }

    // Placement is the decision this task turned on (spec → Supply-side entry): the page primary is
    // opening a row, so the supply affordance is the LAST thing on the page, after both sections. A
    // future edit that moves it above the results inverts the page's stated purpose, and would
    // otherwise pass every other assertion here.
    [Fact]
    public void SupplyEntry_IsTheLastThingOnThePage_UnderTheTeachersFeed()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-forprac")));
        var shell = cut.Find(".pd-shell");
        Assert.Equal("pd-forprac", shell.Children[^1].ClassName);
    }

    [Fact]
    public void SupplyEntry_IsTheLastThingOnThePage_UnderTheStudiosFeedToo()
    {
        Navigation.NavigateTo("/practitioners?feed=studios");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cc--space")));
        var shell = cut.Find(".pd-shell");
        Assert.Equal("pd-forprac", shell.Children[^1].ClassName);
        Assert.Contains("pd-section", shell.Children[^2].ClassName);
    }

    [Fact]
    public void NoResults_WithoutAFilter_OffersNoAction()
    {
        _discover.Results = [];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-note")));
        // Nothing a visitor can do about an empty platform — so nothing is offered.
        Assert.Empty(ResultKeys(cut));
    }

    [Fact]
    public void NoResults_WithAFilter_OffersClearFilter_AndSaysSomethingElse()
    {
        _discover.Results = [];

        var unfiltered = RenderPage();
        unfiltered.WaitForAssertion(() => Assert.Single(unfiltered.FindAll(".pd-note")));
        var unfilteredNote = unfiltered.Find(".pd-note").TextContent;

        Navigation.NavigateTo("/practitioners?disciplines=Qigong");
        var filtered = RenderPage();

        filtered.WaitForAssertion(() => Assert.Single(ResultKeys(filtered)));
        Assert.NotEqual(unfilteredNote, filtered.Find(".pd-note").TextContent);
    }

    [Fact]
    public void SearchFailure_ShowsFriendlyMessage_NotRawExceptionText()
    {
        _discover.Throws = new InvalidOperationException("practitioner.search_unavailable");
        var log = new CapturingLoggerProvider();
        Services.AddSingleton<ILoggerProvider>(log);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=alert]")));
        Assert.DoesNotContain("practitioner.search_unavailable", cut.Markup);
        // The error is recoverable in place: the retry key re-runs the same query.
        Assert.Single(ResultKeys(cut));

        // #6252 — shown to the visitor as a generic alert, previously invisible in Loki.
        var record = Assert.Single(log.Records, r => r.Message.Contains("Practitioner directory refused", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Contains("practitioner.search_unavailable", record.Message, StringComparison.Ordinal);
    }

    // "Is there more?" is answered by asking for one row past the window — there is no total-count
    // read behind this page (spec.md → Paging), so the extra row is the only honest signal.
    [Fact]
    public void ShowMore_AppearsOnlyWhenTheWindowIsOverfull()
    {
        _discover.Results = [.. Enumerable.Range(0, 24).Select(i => Result($"P{i}", $"p{i}", ("Vinyasa", "Wood")))];

        var exactlyFull = RenderPage();
        exactlyFull.WaitForAssertion(() => Assert.Equal(24, PractitionerRows(exactlyFull).Count));
        Assert.Empty(exactlyFull.FindAll(".pd-more"));

        _discover.Results = [.. Enumerable.Range(0, 25).Select(i => Result($"P{i}", $"p{i}", ("Vinyasa", "Wood")))];
        var overfull = RenderPage();

        overfull.WaitForAssertion(() => Assert.Single(overfull.FindAll(".pd-more")));
        // The 25th row was the probe, not content — it must not be rendered.
        Assert.Equal(24, PractitionerRows(overfull).Count);
    }

    // #6824 — the rows and «Показати ще» sit in ONE fixed-height scroller (component-canon §6e), so a
    // longer list never lengthens the page. Asserts the containment AND the keyboard/AT contract: the
    // window is a focusable, named region — a scroller a keyboard user cannot reach is a trap.
    [Fact]
    public void Teachers_RowsAndShowMore_LiveInsideOneFocusableNamedWindow()
    {
        _discover.Results = [.. Enumerable.Range(0, 25).Select(i => Result($"P{i}", $"p{i}", ("Vinyasa", "Wood")))];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-cards")));
        var window = cut.Find(".pd-cards");
        Assert.Equal("region", window.GetAttribute("role"));
        Assert.Equal("0", window.GetAttribute("tabindex"));
        Assert.False(string.IsNullOrWhiteSpace(window.GetAttribute("aria-label")));
        Assert.Equal(24, window.QuerySelectorAll(".cc--person").Length);
        Assert.NotNull(cut.Find(".pd-more"));
    }

    [Fact]
    public void Studios_RowsAndShowMore_LiveInsideOneFocusableNamedWindow()
    {
        _discover.Results = [];
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv")];
        _studios.HasMore = true;

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-cards")));
        var window = cut.Find(".pd-cards");
        Assert.Equal("region", window.GetAttribute("role"));
        Assert.Equal("0", window.GetAttribute("tabindex"));
        Assert.NotNull(window.QuerySelector(".cc--space"));
        Assert.NotNull(cut.Find(".pd-more"));
    }

    // #4965 — window-honest, not a total: the count states what the loaded window can actually prove.
    // Unlike the rest of this suite, PublicResource's compiled satellite resources DO resolve in this
    // test host (ProjectReference pulls the embedded .resx), so the copy itself is asserted rather than
    // an echoed key.
    [Fact]
    public void ResultCount_StatesTheExactCount_WhenTheWindowHoldsEverything()
    {
        _discover.Results =
        [
            Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood")),
            Result("Andriy Bondar", "andriy-bondar", ("Qigong", "Fire")),
        ];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-count")));
        // Exact — the loaded count IS the true total for this filter, not a guess.
        Assert.Equal("2 instructors", cut.Find(".pd-count").TextContent);
    }

    // No total-count read exists behind this page (spec.md → Result count) — an overfull window states
    // a lower bound, never a total it cannot prove.
    [Fact]
    public void ResultCount_StatesALowerBound_WhenTheWindowIsOverfull()
    {
        _discover.Results = [.. Enumerable.Range(0, 25).Select(i => Result($"P{i}", $"p{i}", ("Vinyasa", "Wood")))];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-more")));
        // "24+", never "25" — the 25th row was the probe, not content (see ShowMore_AppearsOnlyWhenTheWindowIsOverfull).
        Assert.Equal("24+ instructors", cut.Find(".pd-count").TextContent);
    }

    // Singular is a distinct form, not "1 practitioners" — the naive-N bug the DoD calls out by name.
    [Fact]
    public void ResultCount_UsesTheSingularForm_ForExactlyOneResult()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-count")));
        Assert.Equal("1 instructor", cut.Find(".pd-count").TextContent);
    }

    // Ukrainian's Slavic three-form rule (1 / 2-4 / 5+) is a different split than en's one/other — the
    // naive "N викладачі" the DoD calls out by name is wrong for most N. Reuses the same helper the
    // Profile hero already ships (ProfileMetaFormatter), so this only proves the wiring, not the rule.
    [Fact]
    public void ResultCount_IsPluralCorrect_ForUkrainian()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            _discover.Results =
            [
                Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood")),
                Result("Andriy Bondar", "andriy-bondar", ("Qigong", "Fire")),
            ];

            var cut = RenderPage();

            cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-count")));
            Assert.Equal("2 викладачі", cut.Find(".pd-count").TextContent);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    // The Studios section deliberately does NOT get a count (spec.md → Result count): its own HasMore
    // answers "are there more CANDIDATE tenants", not "are there more listable results" — a window can
    // return zero listable rows while HasMore is still true, so an "N+" line there would assert a lower
    // bound the data does not support.
    [Fact]
    public void ResultCount_IsAnnouncedOnce_ForTheWholeCell_NotPerList()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv")];
        _studios.HasMore = true;

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-count")));
    }

    [Fact]
    public void ShowMore_GrowsTheRequestedWindow()
    {
        _discover.Results = [.. Enumerable.Range(0, 25).Select(i => Result($"P{i}", $"p{i}", ("Vinyasa", "Wood")))];

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-more")));
        Assert.Equal(25, _discover.LastPageSize);

        cut.Find(".pd-more").Click();

        cut.WaitForAssertion(() => Assert.Equal(49, _discover.LastPageSize));
    }

    // #4118 — the filter is DisciplineMultiSelect (Dropdown mode): opening the trigger and checking a
    // row directly reaches the query, with no element predicate at all.
    [Fact]
    public void DisciplineFilter_IsCarriedInTheUrl_AndReachesTheQuery()
    {
        _discover.Results = [Result("Andriy Bondar", "andriy-bondar", ("Qigong", "Fire"))];

        var cut = RenderPage();
        cut.Find(".dms-trigger").Click();
        // Stub taxonomy: Vinyasa, Flow, Qigong — 3 rows, no element tier.
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".dms-row").Count));

        var qigongRow = cut.FindAll(".dms-row").Single(r => r.TextContent.Contains("Qigong"));
        qigongRow.QuerySelector("input")!.Change(true);

        // A filtered directory is a shareable address, not hidden component state.
        cut.WaitForAssertion(() => Assert.Contains("disciplines=Qigong", Navigation.Uri));
        Assert.Null(_discover.LastElements);
        Assert.Equal(["Qigong"], _discover.LastDisciplines);
    }

    // #4007/#4118 — the Wu Xing element system must never surface as visible text or an ARIA label
    // (docs/product/avatar-nebula-ring.md § Wu Xing suppression rule). DisciplineMultiSelect's own
    // search narrows the same flat row list client-side; it carries no element vocabulary either.
    [Fact]
    public void SearchField_NarrowsTheDisciplineRowList_ByNameOnly()
    {
        _discover.Results = [];

        var cut = RenderPage();
        cut.Find(".dms-trigger").Click();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".dms-row").Count));

        var search = cut.Find(".dms-search input");
        search.Input("Qi");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dms-row")));
        Assert.Equal("Qigong", cut.Find(".dms-row").TextContent.Trim());
    }

    // Caught in review: the row shows the RESOLVED (localized) name, so the search must match against
    // that, not the raw taxonomy Name — otherwise a uk-UA visitor cannot search for the exact text they
    // see on screen (same shape as DisciplineDisplayName.Resolve powering the row label itself).
    [Fact]
    public void SearchField_MatchesTheLocalizedName_NotOnlyTheRawTaxonomyName()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            // DisciplineMultiSelect's tri-state select-all interop (flowosSetIndeterminate) can fire a
            // second time off the re-render the search input below triggers; Loose mode auto-completes
            // any JS call this test doesn't care about instead of hanging on an unmatched invocation.
            JSInterop.Mode = JSRuntimeMode.Loose;
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            _discover.Results = [];

            var cut = RenderPage();
            cut.Find(".dms-trigger").Click();
            cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".dms-row").Count));

            // StubTaxonomyReader's Qigong carries NameUk "Цигун" — the text the row itself renders.
            cut.Find(".dms-search input").Input("Цигун");

            cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dms-row")));
            Assert.Equal("Цигун", cut.Find(".dms-row").TextContent.Trim());
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    // No element name (Wood/Fire/Earth/Metal/Water) may appear anywhere in the rendered markup —
    // colour is the only element signal (regression guard for #4007; #4118's DisciplineMultiSelect dot
    // is the same shape — a CSS class only, never a word). Opens the discipline panel so the dots
    // (`.dms-dot--wood` etc.) are actually in the markup this asserts against — a closed panel renders
    // none of them, and an assertion that never sees its target passes for the wrong reason.
    [Fact]
    public void Markup_NeverExposesAnElementName()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = RenderPage();
        cut.Find(".dms-trigger").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cc")));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".dms-dot")));
        foreach (var name in new[] { "Wood", "Fire", "Earth", "Metal", "Water" })
            Assert.DoesNotContain(name, cut.Markup);
    }

    // #3610 — the Studios section is independent of Practitioners: an empty practitioner search must
    // not prevent studio rows from rendering, and vice versa (each section owns its own load state).
    [Fact]
    public void Studios_RenderOneRowPerStudio_LinkingToItsFrontDoor()
    {
        _discover.Results = [];
        _studios.Items =
        [
            new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv"),
            new StudioDirectoryListItemDto("Riverside Pilates", "riverside-pilates", null),
        ];

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cc--space").Count));
        var rows = cut.FindAll(".cc--space");
        // #3720 — the FRONT DOOR, not the schedule. This assertion read "/s/{slug}/classes" until the
        // row was repointed: the bare route did not exist when this section shipped, #3629 built it,
        // and nothing repointed the row — so every listed studio skipped the page that says what the
        // studio is, and the only route to its published content pages with it.
        Assert.Equal("/s/sunrise-yoga", rows[0].QuerySelector("a.cc-cover")!.GetAttribute("href"));
        Assert.Equal("/s/riverside-pilates", rows[1].QuerySelector("a.cc-cover")!.GetAttribute("href"));
        // A studio with no locality set shows only its name — the row must not blow up or show an
        // empty <span>.
        Assert.Contains("Kyiv", rows[0].QuerySelector(".cc-eyebrow")!.TextContent);
        Assert.DoesNotContain("·", rows[1].QuerySelector(".cc-eyebrow")!.TextContent.Replace("Directory.Card.Studio", ""));
    }

    // #5490 — a studio row carries its own sign, squircle-clad (component-canon §6: place, not person). #9100 — the sign is a cream
    // plate, not an avatar: a logo lies on it as a plain image (FlowAvatar's core would show through its transparent pixels as a dark
    // blot), and a logo-less studio renders the generated initial on the plate, never an empty box.
    [Fact]
    public void Studios_RowSign_WithALogo_RendersThePlainLogo_WithoutOneRendersTheInitial()
    {
        _discover.Results = [];
        _studios.Items =
        [
            new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv", "t.logo123"),
            new StudioDirectoryListItemDto("Riverside Pilates", "riverside-pilates", null),
        ];

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var slots = cut.FindAll(".cc--space .cc-av");
            Assert.Equal(2, slots.Count);

            Assert.Contains("cc-av--sq", slots[0].GetAttribute("class"));
            var logo = slots[0].QuerySelector("img.cc-logo");
            Assert.NotNull(logo);
            Assert.Equal("/media/t.logo123?variant=thumbnail&r=2", logo!.GetAttribute("src"));
            Assert.Null(slots[0].QuerySelector("svg"));
            Assert.Null(slots[0].QuerySelector("text"));

            Assert.Contains("cc-av--sq", slots[1].GetAttribute("class"));
            Assert.Null(slots[1].QuerySelector("img"));
            Assert.Null(slots[1].QuerySelector("svg"));
            Assert.Equal("R", slots[1].QuerySelector(".cc-mono")!.TextContent);
        });
    }

    [Fact]
    public void Studios_Empty_ShowsItsOwnMessage_NoActionOffered()
    {
        _discover.Results = [];
        _studios.Items = [];

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-section .pd-note")));
        Assert.Empty(cut.FindAll(".pd-section .pd-key"));
    }

    [Fact]
    public void Studios_Error_DoesNotTouchThePractitionersFeed()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];
        _studios.Throws = new InvalidOperationException("studio.directory_unavailable");
        var log = new CapturingLoggerProvider();
        Services.AddSingleton<ILoggerProvider>(log);

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-section [role=alert]")));
        // #6706 — the Studios feed failing says nothing about Practitioners: that feed is simply not open,
        // so its read is never issued (and its rows are not on screen).
        Assert.Equal(0, _discover.LastPageSize);
        Assert.Empty(PractitionerRows(cut));
        Assert.DoesNotContain("studio.directory_unavailable", cut.Markup);
        Assert.Single(cut.FindAll(".pd-section .pd-key"));

        // #6252 — same gap, the Studios section: shown as an alert, previously invisible in Loki.
        var record = Assert.Single(log.Records, r => r.Message.Contains("Practitioner directory refused", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Contains("studio.directory_unavailable", record.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Studios_ShowMore_GrowsTheRequestedWindow()
    {
        _discover.Results = [];
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv")];
        _studios.HasMore = true;

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-section .pd-more")));
        Assert.Equal(24, _studios.LastTake);

        cut.Find(".pd-section .pd-more").Click();

        cut.WaitForAssertion(() => Assert.Equal(48, _studios.LastTake));
    }

    // #3888 — the location filter sits ABOVE .pd-filter and narrows BOTH sections at once.
    [Fact]
    public void LocationChips_RenderFromListableLocalities_OneChipPerLocality()
    {
        _studios.Localities = ["Kyiv", "Lviv"];

        var cut = RenderPage();

        // #6716 — an OptionPicker: a leading «All» chip, then one per locality.
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pd-city .opt-chip").Count));
        Assert.Equal("Kyiv", cut.FindAll(".pd-city .opt-chip")[1].TextContent.Trim());
        Assert.Equal("Lviv", cut.FindAll(".pd-city .opt-chip")[2].TextContent.Trim());
    }

    // #10923 (owner 19.11) — the signed-in person's profile city comes first among the likely cities, ahead of the browser's remembered one; an order only, nothing is selected.
    [Fact]
    public void PhoneCityChips_ProfileCityLeads_AheadOfTheRememberedCity_AndSelectsNothing()
    {
        _studios.Localities = ["Kyiv", "Lviv", "Odesa"];
        Services.AddScoped<FlowOS.Web.Geo.IViewerProfileCityClient>(_ => new FixedProfileCityClient("Odesa"));
        JSInterop.Setup<string?>("flowosVisitorCityGet").SetResult("Lviv");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(["Odesa", "Lviv", "Kyiv"], cut.FindAll(".pd-chip--city").Select(c => c.TextContent.Trim()).ToArray()));
        Assert.All(cut.FindAll(".pd-chip--city"), c => Assert.Equal("false", c.GetAttribute("aria-pressed")));
    }

    [Fact]
    public void PhoneCityChips_ProfileCityThatCannotBeRead_LeavesTheOrderAsItWas()
    {
        _studios.Localities = ["Kyiv", "Lviv"];
        Services.AddScoped<FlowOS.Web.Geo.IViewerProfileCityClient>(_ => new FixedProfileCityClient(null, throws: true));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(["Kyiv", "Lviv"], cut.FindAll(".pd-chip--city").Select(c => c.TextContent.Trim()).ToArray()));
    }

    private sealed class FixedProfileCityClient(string? city, bool throws = false) : FlowOS.Web.Geo.IViewerProfileCityClient
    {
        public Task<string?> GetOwnCityAsync(CancellationToken cancellationToken) => throws ? throw new InvalidOperationException("profile unavailable") : Task.FromResult(city);

        public Task<string?> GetCityAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId person, CancellationToken cancellationToken) => GetOwnCityAsync(cancellationToken);
    }

    // #10923 — on a phone the cities are chips of the chip row: the chosen one first, no «All», a tap on the chosen one clears the filter.
    [Fact]
    public void PhoneCityChips_ChosenCityLeads_AndATapOnItClearsTheFilter()
    {
        _studios.Localities = ["Kyiv", "Lviv", "Odesa"];
        Navigation.NavigateTo("/practitioners?locality=Lviv");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pd-chip--city").Count));
        var chips = cut.FindAll(".pd-chip--city");
        Assert.Equal(["Lviv", "Kyiv", "Odesa"], chips.Select(c => c.TextContent.Trim()).ToArray());
        Assert.Equal("true", chips[0].GetAttribute("aria-pressed"));
        Assert.Equal("false", chips[1].GetAttribute("aria-pressed"));

        chips[0].Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("locality=", Navigation.Uri));
    }

    [Fact]
    public void PhoneCityChip_TapOnAnotherCity_NarrowsToIt()
    {
        _studios.Localities = ["Kyiv", "Lviv"];

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pd-chip--city").Count));

        cut.FindAll(".pd-chip--city")[1].Click(); // Lviv

        cut.WaitForAssertion(() => Assert.Contains("locality=Lviv", Navigation.Uri));
    }

    // #10923 (owner 19.11) — a city a guest chose is remembered in the browser (guarded), and only as an order.
    [Fact]
    public void PhoneCityChip_Tap_RemembersTheCityInTheBrowser()
    {
        _studios.Localities = ["Kyiv", "Lviv"];

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pd-chip--city").Count));

        cut.FindAll(".pd-chip--city")[1].Click(); // Lviv

        cut.WaitForAssertion(() => Assert.Contains(JSInterop.Invocations, i => i.Identifier == "flowosVisitorCitySet" && (string?)i.Arguments[0] == "Lviv"));
    }

    [Fact]
    public void NoLocalities_RendersNoLocationFilterRow()
    {
        _studios.Localities = [];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-filter")));
        Assert.Empty(cut.FindAll(".pd-city"));
    }

    [Fact]
    public void LocationFilter_IsCarriedInTheUrl_AndReachesTheOpenFeed()
    {
        _studios.Localities = ["Kyiv", "Lviv"];

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pd-city .opt-chip").Count));

        cut.FindAll(".pd-city .opt-chip")[1].Click(); // Kyiv

        cut.WaitForAssertion(() => Assert.Contains("locality=Kyiv", Navigation.Uri));
        Assert.Equal("Kyiv", _discover.LastLocality);
        // #6706 — the Studios feed is not open, so it has not been read at all.
        Assert.Empty(_studios.AddressLocalityCallHistory);
    }

    [Fact]
    public void LocationFilter_UnderTheStudiosFeed_ReachesTheStudiosRead_AndKeepsTheFeed()
    {
        _studios.Localities = ["Kyiv", "Lviv"];

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pd-city .opt-chip").Count));

        cut.FindAll(".pd-city .opt-chip")[1].Click(); // Kyiv

        cut.WaitForAssertion(() => Assert.Equal("Kyiv", _studios.LastAddressLocality));
        Assert.Contains("feed=studios", Navigation.Uri);
        Assert.Contains("locality=Kyiv", Navigation.Uri);
        Assert.Equal(0, _discover.LastPageSize);
    }

    // #6675 — the name search is selection state: it belongs in the URL, reaches the practitioner query
    // only (the Studios section has no name predicate), and clearing it removes the parameter.
    [Fact]
    public void NameSearch_IsCarriedInTheUrl_AndReachesThePractitionerQuery()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-search-input")));

        cut.Find(".pd-search-input").Change("  Olena ");

        cut.WaitForAssertion(() => Assert.Contains("q=Olena", Navigation.Uri));
        Assert.Equal("Olena", _discover.LastNameContains);
    }

    [Fact]
    public void NameSearch_DirectLoad_PrefillsTheField_AndFiltersFromTheFirstRead()
    {
        Navigation.NavigateTo("/practitioners?q=Olena");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("Olena", _discover.LastNameContains));
        Assert.Equal("Olena", cut.Find(".pd-search-input").GetAttribute("value"));
    }

    [Fact]
    public void NameSearch_Emptied_DropsTheParameter()
    {
        Navigation.NavigateTo("/practitioners?q=Olena");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal("Olena", _discover.LastNameContains));

        cut.Find(".pd-search-input").Change("");

        cut.WaitForAssertion(() => Assert.DoesNotContain("q=", Navigation.Uri));
        Assert.Null(_discover.LastNameContains);
    }

    // #6675 — selection must read without the colour wash: the selected chip carries a check mark the
    // unselected one does not (page-canon: never colour alone). Three cities, so «All» makes four
    // radios and the filter is chips — with two it is a segment (#6727), covered below.
    [Fact]
    public void SelectedCityChip_CarriesACheckMark_UnselectedChipsDoNot()
    {
        _studios.Localities = ["Kyiv", "Lviv", "Odesa"];
        Navigation.NavigateTo("/practitioners?locality=Kyiv");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".pd-city .opt-chip").Count));
        var chips = cut.FindAll(".pd-city .opt-chip");
        Assert.Equal("false", chips[0].GetAttribute("aria-checked")); // «All»
        Assert.Equal("true", chips[1].GetAttribute("aria-checked"));
        Assert.NotNull(chips[1].QuerySelector("svg"));
        Assert.Null(chips[2].QuerySelector("svg"));
    }

    // #6727 — «All» plus two cities are three radios: a segment, whose non-colour cue is the line
    // under the selected one rather than a check mark.
    [Fact]
    public void TwoCities_RenderTheFilterAsASegment_WithTheLineAsTheSelectionCue()
    {
        _studios.Localities = ["Kyiv", "Lviv"];
        Navigation.NavigateTo("/practitioners?locality=Kyiv");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pd-city .opt-seg .opt-chip").Count));
        Assert.Equal("true", cut.FindAll(".pd-city .opt-chip")[1].GetAttribute("aria-checked"));
        Assert.Single(cut.FindAll(".pd-city .opt-seg-line"));
        Assert.Empty(cut.FindAll(".pd-city .opt-chip svg"));
    }

    // #7574 — a teacher's card has two ways in: the cover (the head of /p) and the «Сторінка →» key; neither is a bare
    // wrapper link around the rows, so a nearest-class key can never be nested inside another anchor.
    [Fact]
    public void TeacherCard_LinksItsCoverAndItsPageKey_ToThePublicProfile()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(PractitionerRows(cut)));
        var card = PractitionerRows(cut).Single();
        Assert.Equal("article", card.TagName.ToLowerInvariant());
        Assert.Equal("/p/olena-kravets", card.QuerySelector("a.cc-cover")!.GetAttribute("href"));
        Assert.Equal("/p/olena-kravets", card.QuerySelector("a.cc-page")!.GetAttribute("href"));
        Assert.Empty(card.QuerySelectorAll("a a"));
    }

    // #9108 (DEC-177) — the cover is the main photo under the scrim; without one, the aura of the card's disciplines.
    [Fact]
    public void TeacherCard_CoverIsThePhotoWhenThereIsOne_ElseTheDisciplineAura()
    {
        _discover.Results =
        [
            Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"), ("Qigong", "Water")) with { MainPhotoRef = "p.photo1" },
            Result("Andriy Bondar", "andriy-bondar", ("Qigong", "Fire")),
        ];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, PractitionerRows(cut).Count));
        var withPhoto = PractitionerRows(cut)[0].QuerySelector("a.cc-cover")!;
        Assert.Equal("/media/p.photo1?variant=small&r=2", withPhoto.QuerySelector("img.cc-photo")!.GetAttribute("src"));
        Assert.Empty(withPhoto.QuerySelectorAll(".cc-aura"));

        var aura = PractitionerRows(cut)[1].QuerySelector("a.cc-cover")!;
        Assert.Null(aura.QuerySelector("img.cc-photo"));
        Assert.NotNull(aura.QuerySelector(".cc-aura--a.cc-el--fire"));
    }

    [Fact]
    public void SpaceCard_LinksItsCoverAndItsPageKey_ToTheFrontDoor()
    {
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv")];

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cc--space")));
        Assert.Equal("/s/sunrise-yoga", cut.Find(".cc--space a.cc-cover").GetAttribute("href"));
        Assert.Equal("/s/sunrise-yoga", cut.Find(".cc--space a.cc-page").GetAttribute("href"));
    }

    // #6675 — the filtered-empty state names the filters that are actually active, and only those.
    [Fact]
    public void NoResults_WithFilters_NamesTheFiltersToRelax_AndOnlyThoseActive()
    {
        _discover.Results = [];
        _studios.Localities = ["Kyiv"];
        Navigation.NavigateTo("/practitioners?q=Zzz&locality=Kyiv");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-relax")));
        var relax = cut.Find(".pd-relax").TextContent;
        Assert.Contains("name search", relax);
        Assert.Contains("city", relax);
        Assert.DoesNotContain("discipline", relax);
    }

    [Fact]
    public void ClearFilter_FromEmptyState_AlsoClearsTheNameSearch()
    {
        _discover.Results = [];
        Navigation.NavigateTo("/practitioners?q=Zzz");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(ResultKeys(cut)));

        ResultKeys(cut).Single().Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("q=", Navigation.Uri));
    }

    [Fact]
    public void CityFromTheUrl_IsMatchedToItsOption_CaseInsensitively()
    {
        _studios.Localities = ["Kyiv", "Lviv"];
        Navigation.NavigateTo("/practitioners?locality=kyiv");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pd-city .opt-chip").Count));
        Assert.Equal("true", cut.FindAll(".pd-city .opt-chip")[1].GetAttribute("aria-checked"));
    }

    [Fact]
    public void CityNotInTheOptionList_IsNotAFilter_AndThePickerSaysSo()
    {
        _studios.Localities = ["Kyiv", "Lviv"];
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];
        Navigation.NavigateTo("/practitioners?locality=Nowhere");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(PractitionerRows(cut)));
        Assert.Null(_discover.LastLocality);
        Assert.Equal("true", cut.FindAll(".pd-city .opt-chip")[0].GetAttribute("aria-checked")); // «All»
    }

    [Fact]
    public void SingleLocality_StillRendersAsAFilter_NotAStaticLine()
    {
        _studios.Localities = ["Kyiv"];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pd-city .opt-chip").Count));
        Assert.Empty(cut.FindAll(".pd-city .op-static"));
    }

    [Fact]
    public void AllChip_ClearsTheCity()
    {
        _studios.Localities = ["Kyiv"];

        Navigation.NavigateTo("/practitioners?locality=Kyiv");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal("true", cut.FindAll(".pd-city .opt-chip")[1].GetAttribute("aria-checked")));

        cut.FindAll(".pd-city .opt-chip")[0].Click(); // «All»

        cut.WaitForAssertion(() => Assert.DoesNotContain("locality=", Navigation.Uri));
        Assert.Null(_discover.LastLocality);
    }

    [Fact]
    public void DirectLoad_WithLocalityInUrl_SkipsTheUnfilteredFlash()
    {
        _studios.Localities = ["Kyiv"];
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv")];

        Navigation.NavigateTo("/practitioners?feed=studios&locality=Kyiv");
        var cut = RenderPage();

        // The FIRST studios read the page ever issues must already carry the locality — not an
        // unfiltered read followed by a second, filtered one.
        cut.WaitForAssertion(() => Assert.NotEmpty(_studios.AddressLocalityCallHistory));
        Assert.Equal("Kyiv", _studios.AddressLocalityCallHistory[0]);
        Assert.Single(_studios.AddressLocalityCallHistory);
    }

    [Fact]
    public void Studios_NoResults_WithLocationFilter_OffersClearFilter_AndSaysSomethingElse()
    {
        _studios.Localities = ["Kyiv"];
        _studios.Items = [];

        Navigation.NavigateTo("/practitioners?feed=studios&locality=Kyiv");
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-section .pd-key")));
        Assert.DoesNotContain("No studios have opened", cut.Find(".pd-section .pd-note").TextContent);
    }

    // ---- #6706 — two feeds, one ring --------------------------------------------------------------

    [Fact]
    public void DefaultFeed_IsAll_ReadsBothLists_AndTheSwitcherNamesThreeCells()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = RenderAll();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".cc--person"));
            Assert.Single(cut.FindAll(".cc--space"));
        });
        var tabs = cut.FindAll(".pd-switch [role=radio]");
        Assert.Equal(3, tabs.Count);
        Assert.Equal(["true", "false", "false"], tabs.Select(t => t.GetAttribute("aria-checked")));
        Assert.Empty(cut.FindAll(".pd-search"));
        Assert.Empty(cut.FindAll(".pd-filter"));
    }

    [Fact]
    public void StudiosFeed_ReadsNoPractitioners_AndCarriesCityOnly()
    {
        _studios.Localities = ["Kyiv"];
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv")];

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cc--space")));
        Assert.Equal(0, _discover.LastPageSize);
        Assert.Empty(PractitionerRows(cut));
        Assert.Empty(cut.FindAll(".pd-search"));
        Assert.Empty(cut.FindAll(".pd-filter"));
        Assert.Equal(2, cut.FindAll(".pd-city .opt-chip").Count); // «All» + Kyiv
        Assert.Equal("2", cut.FindAll(".pd-switch [role=radio]").Select((t, i) => (t, i)).Single(x => x.t.GetAttribute("aria-checked") == "true").i.ToString());
    }

    // ---- #6720 — phone-only filter toggle, per-feed epilogue -------------------------------------

    // #8389 — the totals of the switcher (board: «Викладачі 171», «Простори 77»), read for the city alone.
    [Fact]
    public void Switcher_ShowsTheTotalOfEachList()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood")), Result("Ivan Petrenko", "ivan-petrenko", ("Hatha", "Fire"))];
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv")];

        var cut = RenderAll();

        cut.WaitForAssertion(() =>
        {
            var tabs = cut.FindAll(".pd-switch .seg-item").Select(t => t.TextContent.Trim()).ToList();
            Assert.Equal(["All", "Instructors 2", "Spaces 1"], tabs, StringComparer.Ordinal);
        });
    }

    [Fact]
    public void Switcher_DrawsNoNumber_WhenAChipNarrowsTheWindow_OrTheReadFails()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];
        Navigation.NavigateTo("/practitioners?online=1");

        var chipped = Render<PractitionerDirectoryPage>();
        chipped.WaitForAssertion(() => Assert.NotEmpty(chipped.FindAll(".pd-switch .seg-item")));
        Assert.DoesNotContain(chipped.FindAll(".pd-switch .seg-item"), t => t.TextContent.Any(char.IsDigit));

        _discover.Throws = new InvalidOperationException("practitioner.search_unavailable");
        Navigation.NavigateTo("/practitioners");

        var failed = Render<PractitionerDirectoryPage>();
        failed.WaitForAssertion(() => Assert.NotEmpty(failed.FindAll(".pd-switch .seg-item")));
        Assert.DoesNotContain(failed.FindAll(".pd-switch .seg-item"), t => t.TextContent.Any(char.IsDigit));
    }

    // PractitionersPhone: the chips are the row under the switcher and the toggle sits below it, so a collapsed
    // bar still has its chips on screen (CSS hides only the other controls).
    [Fact]
    public void FilterToggle_SitsBelowTheBar_SoTheChipRowComesFirst()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(PractitionerRows(cut)));

        Assert.NotEmpty(cut.FindAll(".pd-filterbar .pd-chips .pd-chip"));
        Assert.Contains("pd-filters-toggle", cut.Find(".pd-filterbar").NextElementSibling!.ClassName);
    }

    // Collapsed is the default on EVERY load (spec → Filters collapse on a phone); whether that hides
    // anything is CSS's call (max-width: 599px), so what is asserted here is the state the CSS reads.
    [Fact]
    public void FilterBar_StartsCollapsed_AndTheToggleOpensAndClosesIt()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(PractitionerRows(cut)));

        var toggle = cut.Find(".pd-filters-toggle");
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
        Assert.Equal(cut.Find(".pd-filterbar").Id, toggle.GetAttribute("aria-controls"));
        Assert.DoesNotContain("pd-filterbar--open", cut.Find(".pd-filterbar").ClassName);

        toggle.Click();
        Assert.Equal("true", cut.Find(".pd-filters-toggle").GetAttribute("aria-expanded"));
        Assert.Contains("pd-filterbar--open", cut.Find(".pd-filterbar").ClassName);

        cut.Find(".pd-filters-toggle").Click();
        Assert.DoesNotContain("pd-filterbar--open", cut.Find(".pd-filterbar").ClassName);
    }

    // A collapsed bar must not hide that a filter is on: the toggle names each active one, in the
    // bar's order. Open, the controls say it themselves and the summary is empty.
    [Fact]
    public void CollapsedToggle_NamesTheActiveFilters_AndGoesQuietWhenOpen()
    {
        _studios.Localities = ["Kyiv"];
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        Navigation.NavigateTo("/practitioners?q=olena&locality=Kyiv&disciplines=Vinyasa,Flow");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(PractitionerRows(cut)));

        var summary = cut.Find(".pd-filters-sum").TextContent;
        Assert.Contains("olena", summary);
        Assert.Contains("Kyiv", summary);
        Assert.Contains("2", summary);
        Assert.True(summary.IndexOf("olena", StringComparison.Ordinal) < summary.IndexOf("Kyiv", StringComparison.Ordinal));

        cut.Find(".pd-filters-toggle").Click();
        Assert.Equal("", cut.Find(".pd-filters-sum").TextContent);
    }

    [Fact]
    public void CollapsedToggle_WithNoFilter_SaysNothing()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(PractitionerRows(cut)));

        Assert.Equal("", cut.Find(".pd-filters-sum").TextContent);
    }

    // q/disciplines stay in the URL under the Studios feed but do not narrow it, so the summary there
    // names the city alone — naming them would claim a filter that feed does not have.
    [Fact]
    public void CollapsedToggle_UnderTheStudiosFeed_NamesTheCityOnly()
    {
        _studios.Localities = ["Kyiv"];
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv")];

        Navigation.NavigateTo("/practitioners?feed=studios&q=olena&locality=Kyiv&disciplines=Vinyasa");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cc--space")));

        Assert.Equal("Kyiv", cut.Find(".pd-filters-sum").TextContent);
    }

    [Fact]
    public void StudiosFeed_WithNoLocalities_KeepsTheBarOnlyForTheAmenityFilter()
    {
        // Until #7666 the spaces bar was the city picker alone, so no listable locality meant no bar to toggle.
        // It now also carries the amenity filter: the bar stays, and the city picker is still absent.
        _studios.Localities = [];

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cc--space")));

        Assert.NotEmpty(cut.FindAll(".pd-filters-toggle"));
        Assert.NotEmpty(cut.FindAll(".pd-cond"));
        Assert.Empty(cut.FindAll(".pd-city"));
    }

    // The epilogue speaks to the supply side of the feed on screen: the Studios feed invites a host,
    // through the same door and with the door's own `host` intent (sign-in spec → Registration intent).
    [Fact]
    public void SupplyEntry_UnderTheStudiosFeed_CarriesTheHostIntent()
    {
        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cc--space")));
        Assert.Equal(
            "/account/sign-in?intent=host",
            cut.Find(".pd-forprac a").GetAttribute("href"));
        Assert.Single(cut.FindAll(".pd-forprac a"));
    }

    [Fact]
    public void UnknownFeedValue_BehavesAsAll()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        Navigation.NavigateTo("/practitioners?feed=nonsense");
        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Single(PractitionerRows(cut));
            Assert.Single(cut.FindAll(".cc--space"));
        });
    }

    [Fact]
    public void Switcher_ToSpaces_KeepsEveryFilter()
    {
        Navigation.NavigateTo("/practitioners?feed=teachers&q=Olena&locality=Kyiv&disciplines=Vinyasa");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pd-switch [role=radio]").Count));

        cut.FindAll(".pd-switch [role=radio]")[2].Click();

        cut.WaitForAssertion(() => Assert.Contains("feed=studios", Navigation.Uri));
        Assert.Contains("q=Olena", Navigation.Uri);
        Assert.Contains("locality=Kyiv", Navigation.Uri);
        Assert.Contains("disciplines=Vinyasa", Navigation.Uri);
    }

    [Fact]
    public void Switcher_ToAll_DropsOnlyTheFeedParameter()
    {
        Navigation.NavigateTo("/practitioners?feed=studios&q=Olena&locality=Kyiv");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pd-switch [role=radio]").Count));

        cut.FindAll(".pd-switch [role=radio]")[0].Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("feed=", Navigation.Uri));
        Assert.Contains("q=Olena", Navigation.Uri);
        Assert.Contains("locality=Kyiv", Navigation.Uri);
    }

    [Fact]
    public void StudiosFeed_ClearFilter_ClearsOnlyTheCity()
    {
        _studios.Localities = ["Kyiv"];
        _studios.Items = [];

        Navigation.NavigateTo("/practitioners?feed=studios&q=Olena&locality=Kyiv");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-section .pd-key")));

        cut.Find(".pd-section .pd-key").Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("locality=", Navigation.Uri));
        Assert.Contains("feed=studios", Navigation.Uri);
        Assert.Contains("q=Olena", Navigation.Uri);
    }

    [Fact]
    public void ClearFilter_FromEmptyState_ClearsBothDisciplineAndLocation()
    {
        _discover.Results = [];
        _studios.Localities = ["Kyiv"];

        Navigation.NavigateTo("/practitioners?disciplines=Qigong&locality=Kyiv");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(ResultKeys(cut)));

        ResultKeys(cut).Single().Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("locality=", Navigation.Uri));
        Assert.DoesNotContain("disciplines=", Navigation.Uri);
    }

    // ---- #7574 — catalog cards, the switcher, the chips ----------------------------------------------------------------

    private static CatalogClass Class(string title, DateTimeOffset start, int capacity = 10, int free = 4, bool online = false, bool today = false,
        string? instructor = "Olena", string? studio = "Sunrise Yoga Studio", long? price = 25000) =>
        new(Guid.NewGuid(), "sunrise-yoga", studio, title, start, start.AddHours(1), instructor, capacity, free, price, online, today);

    private IPublicScheduleClient WithSchedule(Dictionary<Guid, CatalogSubjectSchedule>? byActor = null, Dictionary<Guid, CatalogSubjectSchedule>? byTenant = null)
    {
        var client = Substitute.For<IPublicScheduleClient>();
        client.GetCatalogScheduleAsync(Arg.Any<CatalogScheduleRequest>(), Arg.Any<CancellationToken>())
            .Returns(new CatalogSchedule(byActor ?? [], byTenant ?? []));
        Services.AddSingleton(client);
        return client;
    }

    [Fact]
    public void TeacherCard_ShowsItsNearestClasses_AndABookKeyForTheFirst()
    {
        var actor = Guid.NewGuid();
        var first = Class("Evening vinyasa", DateTimeOffset.UtcNow.AddHours(5), today: true);
        var second = Class("Morning hatha", DateTimeOffset.UtcNow.AddDays(1), free: 0);
        _discover.Results = [Result("Olena Kravets", "olena-kravets", actor, ("Vinyasa", "Wood"))];
        WithSchedule(byActor: new() { [actor] = new CatalogSubjectSchedule([first, second], false, true, null) });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cc--person .cc-row").Count));
        var titles = cut.FindAll(".cc--person .cc-title").Select(t => t.TextContent);
        Assert.Equal(["Evening vinyasa", "Morning hatha"], titles);
        Assert.Equal(first.BookingHref, cut.Find(".cc--person a.cc-key").GetAttribute("href"));
        // Full class → the waitlist, not a price (D36-P2).
        Assert.Matches("(?i)waitlist|У чергу", cut.FindAll(".cc--person .cc-side")[1].TextContent);
    }

    [Fact]
    public void TeacherCard_WithNoClass_HasNoRowsAndNoBookKey_OnlyThePageKey()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];
        WithSchedule();

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(PractitionerRows(cut)));
        Assert.Empty(cut.FindAll(".cc-row"));
        Assert.Empty(cut.FindAll("a.cc-key"));
        Assert.Single(cut.FindAll("a.cc-page"));
    }

    [Fact]
    public void AllCell_ReadsTheScheduleOnce_ForEveryTeacherAndEverySpaceOnScreen()
    {
        var actor = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        _discover.Results = [Result("Olena Kravets", "olena-kravets", actor, ("Vinyasa", "Wood"))];
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv", null, tenant)];
        var client = WithSchedule();

        var cut = RenderAll();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cc").Count));
        client.Received(1).GetCatalogScheduleAsync(
            Arg.Is<CatalogScheduleRequest>(r => r.ActorIds.Contains(actor) && r.TenantIds.Contains(tenant)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AllCell_OrdersByTheNearestClass_AndPutsCardsWithoutOneLast()
    {
        var soon = Guid.NewGuid();
        var later = Guid.NewGuid();
        var spaceTenant = Guid.NewGuid();
        _discover.Results =
        [
            Result("Later Teacher", "later", later, ("Vinyasa", "Wood")),
            Result("Soon Teacher", "soon", soon, ("Vinyasa", "Wood")),
            Result("Idle Teacher", "idle", ("Vinyasa", "Wood")),
        ];
        _studios.Items = [new StudioDirectoryListItemDto("Middle Space", "middle", null, null, spaceTenant)];
        var now = DateTimeOffset.UtcNow;
        WithSchedule(
            new()
            {
                [soon] = new CatalogSubjectSchedule([Class("a", now.AddHours(1))], false, false, null),
                [later] = new CatalogSubjectSchedule([Class("b", now.AddHours(9))], false, false, null),
            },
            new() { [spaceTenant] = new CatalogSubjectSchedule([Class("c", now.AddHours(4))], false, false, null) });

        var cut = RenderAll();

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".cc").Count));
        Assert.Equal(["Soon Teacher", "Middle Space", "Later Teacher", "Idle Teacher"], cut.FindAll(".cc-name").Select(n => n.TextContent));
    }

    [Fact]
    public void OnlineChip_KeepsOnlyThoseWithAnOnlineClass_AndSaysItIsPressed()
    {
        var online = Guid.NewGuid();
        var offline = Guid.NewGuid();
        _discover.Results =
        [
            Result("Online Teacher", "on", online, ("Vinyasa", "Wood")),
            Result("Offline Teacher", "off", offline, ("Vinyasa", "Wood")),
        ];
        WithSchedule(new()
        {
            [online] = new CatalogSubjectSchedule([Class("z", DateTimeOffset.UtcNow.AddHours(2), online: true)], true, false, null),
            [offline] = new CatalogSubjectSchedule([Class("y", DateTimeOffset.UtcNow.AddHours(2))], false, false, null),
        });
        Navigation.NavigateTo("/practitioners?feed=teachers&online=1");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(["Online Teacher"], cut.FindAll(".cc-name").Select(n => n.TextContent)));
        Assert.Equal("true", cut.FindAll(".pd-chip")[0].GetAttribute("aria-pressed"));
        Assert.Equal("false", cut.FindAll(".pd-chip")[1].GetAttribute("aria-pressed"));
    }

    [Fact]
    public void RentalChip_LeavesOnlySpacesThatLetHallsByTheHour_AndTheirCardShowsFreeWindows()
    {
        var hourly = Guid.NewGuid();
        var classOnly = Guid.NewGuid();
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];
        _studios.Items =
        [
            new StudioDirectoryListItemDto("Hall Line", "line", "Kyiv", null, hourly),
            new StudioDirectoryListItemDto("Class Studio", "classes", "Kyiv", null, classOnly),
        ];
        var start = DateTimeOffset.UtcNow.AddHours(3);
        var window = new CatalogFreeWindow(Guid.NewGuid(), "Small hall", start, start.AddHours(3), 25000, IsEvening: false);
        WithSchedule(byTenant: new()
        {
            [hourly] = new CatalogSubjectSchedule([], false, false, new CatalogRental(2, 14, 25000, 6, [window])),
            [classOnly] = new CatalogSubjectSchedule([Class("c", start)], false, false, null),
        });
        Navigation.NavigateTo("/practitioners?feed=all&rental=1");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(["Hall Line"], cut.FindAll(".cc-name").Select(n => n.TextContent)));
        Assert.Empty(PractitionerRows(cut));
        Assert.Single(cut.FindAll(".cc--space .cc-row"));
        Assert.Contains("Small hall", cut.Find(".cc--space .cc-title").TextContent);
        Assert.Contains("–", cut.Find(".cc--space .cc-time--range").TextContent);
        Assert.Single(cut.FindAll(".cc--space .cc-rows--range"));
        Assert.Matches("(?i)free time|вільний час", cut.Find(".cc--space a.cc-key").TextContent);
        Assert.Equal("/s/line", cut.Find(".cc--space a.cc-key").GetAttribute("href"));
    }

    [Fact]
    public void ChipClick_WritesItToTheUrl_KeepingTheFeed()
    {
        Navigation.NavigateTo("/practitioners?feed=teachers");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-chip")));

        cut.FindAll(".pd-chip")[1].Click();

        cut.WaitForAssertion(() => Assert.Contains("today=1", Navigation.Uri));
        Assert.Contains("feed=teachers", Navigation.Uri);
    }

    [Fact]
    public void TeachersCell_OffersNoRentalChip()
    {
        Navigation.NavigateTo("/practitioners?feed=teachers");
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-chip")));
        Assert.Equal(2, cut.FindAll(".pd-chip").Count);
    }

    [Fact]
    public void ScheduleFailure_StillShowsTheCards_WithoutRows()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];
        var client = Substitute.For<IPublicScheduleClient>();
        client.GetCatalogScheduleAsync(Arg.Any<CatalogScheduleRequest>(), Arg.Any<CancellationToken>())
            .Returns<CatalogSchedule>(_ => throw new InvalidOperationException("schedule.unavailable"));
        Services.AddSingleton(client);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(PractitionerRows(cut)));
        Assert.Empty(cut.FindAll(".cc-row"));
    }

    private static PractitionerSearchResultReadModel Result(
        string displayName, string slug, params (string Name, string Element)[] disciplines) =>
        Result(displayName, slug, Guid.NewGuid(), disciplines);

    private static PractitionerSearchResultReadModel Result(
        string displayName, string slug, Guid actorId, params (string Name, string Element)[] disciplines) =>
        new(Guid.NewGuid(), displayName, slug,
            [.. disciplines.Select(d => new DisciplineSearchItemDto(d.Name, d.Element))],
            actorId);

    private sealed class StubTaxonomyReader : IDisciplineTaxonomyReader
    {
        private static readonly DisciplineTaxonomyEntry[] Entries =
        [
            new("Vinyasa", "Wood", "Віньяса"),
            new("Flow", "Wood", "Флоу"),
            new("Qigong", "Fire", "Цигун"),
        ];

        public bool TryGetElement(string disciplineName, out string element)
        {
            var match = Entries.FirstOrDefault(e => e.Name == disciplineName);
            element = match?.Element ?? string.Empty;
            return match is not null;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => Entries;
    }

    private sealed class FakeDiscoverClient : IDiscoverClient
    {
        public IReadOnlyList<PractitionerSearchResultReadModel> Results { get; set; } = [];
        public Exception? Throws { get; set; }
        public int Searches { get; private set; }
        public int LastPageSize { get; private set; }
        public IReadOnlyList<string>? LastElements { get; private set; }
        public IReadOnlyList<string>? LastDisciplines { get; private set; }
        public string? LastLocality { get; private set; }
        public string? LastNameContains { get; private set; }

        public Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
            IReadOnlyList<string>? elements, IReadOnlyList<string>? disciplines, string? locality, string? nameContains, int pageSize, CancellationToken ct)
        {
            Searches++;
            LastNameContains = nameContains;
            LastElements = elements;
            LastDisciplines = disciplines;
            LastLocality = locality;
            LastPageSize = pageSize;

            if (Throws is not null)
                throw Throws;

            return Task.FromResult<IReadOnlyList<PractitionerSearchResultReadModel>>(
                [.. Results.Take(pageSize)]);
        }

        public Task<IReadOnlyList<SpaceSearchResultDto>> SearchSpacesAsync(
            IReadOnlyList<string>? disciplineNames, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<int> CountPractitionersAsync(string? locality, CancellationToken ct)
            => Throws is not null ? throw Throws : Task.FromResult(Results.Count);
    }

    private sealed class FakeStudioDirectoryClient : IPublicStudioDirectoryClient
    {
        public IReadOnlyList<StudioDirectoryListItemDto> Items { get; set; } = [];
        public IReadOnlyList<string> Localities { get; set; } = [];
        public bool HasMore { get; set; }
        public Exception? Throws { get; set; }
        public int LastTake { get; private set; }
        public string? LastAddressLocality { get; private set; }
        public IReadOnlyList<string>? LastAmenityKeys { get; private set; }
        public IReadOnlyList<string>? LastDisciplineNames { get; private set; }
        public List<string?> AddressLocalityCallHistory { get; } = [];

        public Task<(IReadOnlyList<StudioDirectoryListItemDto> Items, bool HasMore)> GetListableStudiosAsync(
            int take, CancellationToken cancellationToken, string? addressLocality = null,
            IReadOnlyList<string>? amenityKeys = null, IReadOnlyList<string>? disciplineNames = null)
        {
            LastTake = take;
            LastAmenityKeys = amenityKeys;
            LastDisciplineNames = disciplineNames;
            LastAddressLocality = addressLocality;
            AddressLocalityCallHistory.Add(addressLocality);

            if (Throws is not null)
                throw Throws;

            return Task.FromResult((Items, HasMore));
        }

        public Task<IReadOnlyList<string>> GetListableLocalitiesAsync(CancellationToken cancellationToken)
            => Task.FromResult(Localities);

        public Task<int> CountListableStudiosAsync(string? addressLocality, CancellationToken cancellationToken)
            => Throws is not null ? throw Throws : Task.FromResult(Items.Count);

        public Task<IReadOnlyList<TenantId>> GetListableTenantIdsAsync(string? addressLocality, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<ListablePlaceRef>> GetAllListablePlacesAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<ListableStudioRef>> GetAllListableStudiosAsync(
            CancellationToken cancellationToken)
        {
            if (Throws is not null)
                throw Throws;

            return Task.FromResult<IReadOnlyList<ListableStudioRef>>(
                Items.Select(item => new ListableStudioRef(TenantId.New(), item.Slug)).ToList());
        }
    }

    // #5455 — same shape as PractitionerPublicProfileAuraTests' own fake: GetManyAsync only returns
    // the actor ids that actually have a face, matching the real client's "absent key = no photo" rule.
    private sealed class FakePersonAvatarClient : IPersonAvatarClient
    {
        public Dictionary<Guid, string> Faces { get; } = [];

        public Task<string?> GetAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult(Faces.GetValueOrDefault(actorId.Value));

        public Task<IReadOnlyDictionary<Guid, string>> GetManyAsync(
            IReadOnlyCollection<PlatformActorId> actorIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<Guid, string>>(
                actorIds.Where(a => Faces.ContainsKey(a.Value)).ToDictionary(a => a.Value, a => Faces[a.Value]));

        public Task<string?> SetAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken ct)
            => throw new NotSupportedException();

        public Task ClearAsync(PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
    }

    // #9976 4d (D52-C13) — the switch starts with «Заняття», which leads to the class catalogue, and only while the catalogue has a page.
    [Fact]
    public void TheSwitch_StartsWithTheClassCatalogue_WhenItExists_AndNavigatesThere()
    {
        Services.AddScoped<FlowOS.Web.ClassCatalogue.IClassCatalogueLinks>(_ => new CatalogueExists(true));

        var cut = RenderAll();

        var tabs = cut.FindAll(".pd-switch [role='tab'], .pd-switch button");
        Assert.StartsWith("Classes", tabs[0].TextContent.Trim(), StringComparison.Ordinal);   // this suite runs in English
        tabs[0].Click();
        Assert.EndsWith("/classes", Navigation.Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSwitch_HasNoClassesTab_WhileThereIsNoCatalogue()
    {
        Services.AddScoped<FlowOS.Web.ClassCatalogue.IClassCatalogueLinks>(_ => new CatalogueExists(false));

        var cut = RenderAll();

        Assert.DoesNotContain(cut.FindAll(".pd-switch [role='tab'], .pd-switch button"), e => e.TextContent.Trim().StartsWith("Classes", StringComparison.Ordinal));
    }

    private sealed class CatalogueExists(bool exists) : FlowOS.Web.ClassCatalogue.IClassCatalogueLinks
    {
        public Task<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?> ForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) => Task.FromResult<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?>(null);

        public Task<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?> GuideForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) => Task.FromResult<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?>(null);

        public Task<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?> ForTeacherAsync(string teacherSlug, CancellationToken cancellationToken) => Task.FromResult<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?>(null);

        public Task<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?> ForDirectionAsync(string directionKey, CancellationToken cancellationToken) => Task.FromResult<FlowOS.Web.ClassCatalogue.ClassCatalogueLink?>(null);

        public Task<string?> CityPathAsync(string city, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task<bool> CatalogueExistsAsync(CancellationToken cancellationToken) => Task.FromResult(exists);
    }
}

// #6252 — records what the page logged, so the refusal tests above can assert on a real log line. Mirrors
// BookingPageTests.cs's own copy (file-scoped, so not shared across test files).
file sealed class CapturingLoggerProvider : ILoggerProvider
{
    public List<(LogLevel Level, string Message)> Records { get; } = [];

    public ILogger CreateLogger(string categoryName) => new Recorder(Records);

    public void Dispose() { }

    private sealed class Recorder(List<(LogLevel, string)> records) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => records.Add((logLevel, formatter(state, exception)));
    }
}
