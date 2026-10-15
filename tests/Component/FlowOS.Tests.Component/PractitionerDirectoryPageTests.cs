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
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
        [.. cut.FindAll(".pd-row").Where(e => e.Closest(".pd-section") is null)];

    // #4966 — the supply-side strip is a `.pd-key` that sits OUTSIDE both sections and renders in every
    // state, including both empty ones (spec → Supply-side entry). Every pre-#4966 `.pd-key` assertion
    // means "a key offered to the VISITOR about these results", which is a different key in a different
    // place; four of them broke on the raw count. Same scoping shape as PractitionerRows above.
    private static IReadOnlyList<AngleSharp.Dom.IElement> ResultKeys(IRenderedComponent<PractitionerDirectoryPage> cut) =>
        [.. cut.FindAll(".pd-key").Where(e => e.Closest(".pd-forprac") is null)];

    public PractitionerDirectoryPageTests()
    {
        Services.AddSingleton<IDisciplineTaxonomyReader>(new StubTaxonomyReader());
        Services.AddSingleton<IDiscoverClient>(_discover);
        Services.AddSingleton<IPublicStudioDirectoryClient>(_studios);
        Services.AddSingleton<IPersonAvatarClient>(_avatars);
        Services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader>(
            FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCatalogueReader.FromJson(AmenityCatalogue));
    }

    private const string AmenityCatalogue = """
        { "version": "v1",
          "disciplines": [ { "name": "Vinyasa", "element": "Wood" } ],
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

        var cut = Render<PractitionerDirectoryPage>();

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

        var cut = Render<PractitionerDirectoryPage>();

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
        var cut = Render<PractitionerDirectoryPage>();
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
        var cut = Render<PractitionerDirectoryPage>();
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

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["power.generator", "comfort.shower"], _studios.LastAmenityKeys);
            Assert.All(cut.FindAll(".pd-cond-pill"), p => Assert.Equal("true", p.GetAttribute("aria-pressed")));
        });
    }

    [Fact]
    public void SpacesFeed_AnUnknownConditionKey_IsDropped_NotPassedOn()
    {
        Navigation.NavigateTo("/practitioners?feed=studios&conditions=power.generator,power.nuclear");

        var cut = Render<PractitionerDirectoryPage>();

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

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".pd-note"));
            Assert.Contains(cut.FindAll(".pd-key"), k => k.Closest(".pd-forprac") is null);
        });
    }

    [Fact]
    public void TeachersFeed_HasNoAmenityFilter()
    {
        var cut = Render<PractitionerDirectoryPage>();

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

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Equal(2, PractitionerRows(cut).Count));
        Assert.Equal("/p/olena-kravets", PractitionerRows(cut)[0].GetAttribute("href"));
        Assert.Equal("/p/andriy-bondar", PractitionerRows(cut)[1].GetAttribute("href"));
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

        var cut = Render<PractitionerDirectoryPage>();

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

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() =>
        {
            // #5490 — Studios now renders its own `.pd-row-av` too (same class, its own avatar), so this
            // scopes to the Practitioners section only, same convention as PractitionerRows above.
            var slots = cut.FindAll(".pd-row-av").Where(e => e.Closest(".pd-section") is null).ToList();
            Assert.Equal(2, slots.Count);

            var photoSlot = slots[0];
            var img = photoSlot.QuerySelector("image");
            Assert.NotNull(img);
            Assert.Equal("/media/p.avatar123", img!.GetAttribute("href"));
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
            Assert.Equal("summary", cut.Find("meta[name='twitter:card']").GetAttribute("content"));
            Assert.Single(cut.FindAll("meta[name='twitter:title']"));
            Assert.Single(cut.FindAll("meta[name='twitter:description']"));
        });
    }

    // The element colour must come from the ink twin (#3595), never the raw fill token: --metal is
    // 2.21:1 on --paper as label text. The class is the carrier, so the class is what is asserted.
    [Fact]
    public void DisciplineTag_CarriesItsElementModifierClass()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-disc--wood")));
    }

    // #5491 — a row must remain a row: an uncapped discipline list rendered every chip the practitioner
    // had (measured on staging: 36 of 37), pushing the name below a wall of text. Fixture deliberately
    // exceeds the cap (12 > RowDisciplineCap=10), so a test that merely counts SOME chips for a small
    // fixture cannot pass — the issue's own regression-test requirement.
    [Fact]
    public void DisciplineList_CapsAt10_AndStatesTheOverflowCount()
    {
        var twelve = Enumerable.Range(1, 12).Select(i => ($"Discipline{i}", "Wood")).ToArray();
        _discover.Results = [Result("Olena Kravets", "olena-kravets", twelve)];

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(10, cut.FindAll(".pd-row-disc .pd-disc").Count);
            Assert.Equal("+2", cut.Find(".pd-disc-more").TextContent);
        });
        // The overflow affix names a count, not a discipline — no element modifier class.
        Assert.DoesNotContain("pd-disc--", cut.Find(".pd-disc-more").GetAttribute("class"));
    }

    // A practitioner at exactly the cap must render every chip and no overflow affix at all.
    [Fact]
    public void DisciplineList_AtExactlyTheCap_RendersNoOverflowAffix()
    {
        var ten = Enumerable.Range(1, 10).Select(i => ($"Discipline{i}", "Wood")).ToArray();
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ten)];

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Equal(10, cut.FindAll(".pd-row-disc .pd-disc").Count));
        Assert.Empty(cut.FindAll(".pd-disc-more"));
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
        var cut = Render<PractitionerDirectoryPage>();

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

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-forprac")));
        Assert.Equal(
            "/account/sign-in?mode=register&intent=teach",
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

        var cut = Render<PractitionerDirectoryPage>();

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

        var cut = Render<PractitionerDirectoryPage>();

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

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-forprac")));
        var shell = cut.Find(".pd-shell");
        Assert.Equal("pd-forprac", shell.Children[^1].ClassName);
    }

    [Fact]
    public void SupplyEntry_IsTheLastThingOnThePage_UnderTheStudiosFeedToo()
    {
        Navigation.NavigateTo("/practitioners?feed=studios");

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-section .pd-row")));
        var shell = cut.Find(".pd-shell");
        Assert.Equal("pd-forprac", shell.Children[^1].ClassName);
        Assert.Contains("pd-section", shell.Children[^2].ClassName);
    }

    [Fact]
    public void NoResults_WithoutAFilter_OffersNoAction()
    {
        _discover.Results = [];

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-note")));
        // Nothing a visitor can do about an empty platform — so nothing is offered.
        Assert.Empty(ResultKeys(cut));
    }

    [Fact]
    public void NoResults_WithAFilter_OffersClearFilter_AndSaysSomethingElse()
    {
        _discover.Results = [];

        var unfiltered = Render<PractitionerDirectoryPage>();
        unfiltered.WaitForAssertion(() => Assert.Single(unfiltered.FindAll(".pd-note")));
        var unfilteredNote = unfiltered.Find(".pd-note").TextContent;

        Navigation.NavigateTo("/practitioners?disciplines=Qigong");
        var filtered = Render<PractitionerDirectoryPage>();

        filtered.WaitForAssertion(() => Assert.Single(ResultKeys(filtered)));
        Assert.NotEqual(unfilteredNote, filtered.Find(".pd-note").TextContent);
    }

    [Fact]
    public void SearchFailure_ShowsFriendlyMessage_NotRawExceptionText()
    {
        _discover.Throws = new InvalidOperationException("practitioner.search_unavailable");
        var log = new CapturingLoggerProvider();
        Services.AddSingleton<ILoggerProvider>(log);

        var cut = Render<PractitionerDirectoryPage>();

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

        var exactlyFull = Render<PractitionerDirectoryPage>();
        exactlyFull.WaitForAssertion(() => Assert.Equal(24, PractitionerRows(exactlyFull).Count));
        Assert.Empty(exactlyFull.FindAll(".pd-more"));

        _discover.Results = [.. Enumerable.Range(0, 25).Select(i => Result($"P{i}", $"p{i}", ("Vinyasa", "Wood")))];
        var overfull = Render<PractitionerDirectoryPage>();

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

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-window")));
        var window = cut.Find(".pd-window");
        Assert.Equal("region", window.GetAttribute("role"));
        Assert.Equal("0", window.GetAttribute("tabindex"));
        Assert.False(string.IsNullOrWhiteSpace(window.GetAttribute("aria-label")));
        Assert.Equal(24, window.QuerySelectorAll(".pd-row").Length);
        Assert.NotNull(window.QuerySelector(".pd-more"));
    }

    [Fact]
    public void Studios_RowsAndShowMore_LiveInsideOneFocusableNamedWindow()
    {
        _discover.Results = [];
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv")];
        _studios.HasMore = true;

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-window")));
        var window = cut.Find(".pd-window");
        Assert.Equal("region", window.GetAttribute("role"));
        Assert.Equal("0", window.GetAttribute("tabindex"));
        Assert.NotNull(window.QuerySelector(".pd-row--studio"));
        Assert.NotNull(window.QuerySelector(".pd-more"));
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

        var cut = Render<PractitionerDirectoryPage>();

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

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-more")));
        // "24+", never "25" — the 25th row was the probe, not content (see ShowMore_AppearsOnlyWhenTheWindowIsOverfull).
        Assert.Equal("24+ instructors", cut.Find(".pd-count").TextContent);
    }

    // Singular is a distinct form, not "1 practitioners" — the naive-N bug the DoD calls out by name.
    [Fact]
    public void ResultCount_UsesTheSingularForm_ForExactlyOneResult()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = Render<PractitionerDirectoryPage>();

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

            var cut = Render<PractitionerDirectoryPage>();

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
    public void ResultCount_IsNotOfferedOnTheStudiosSection()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv")];
        _studios.HasMore = true;

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-count")));
        Assert.Empty(cut.FindAll(".pd-section .pd-count"));
    }

    [Fact]
    public void ShowMore_GrowsTheRequestedWindow()
    {
        _discover.Results = [.. Enumerable.Range(0, 25).Select(i => Result($"P{i}", $"p{i}", ("Vinyasa", "Wood")))];

        var cut = Render<PractitionerDirectoryPage>();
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

        var cut = Render<PractitionerDirectoryPage>();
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

        var cut = Render<PractitionerDirectoryPage>();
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

            var cut = Render<PractitionerDirectoryPage>();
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

        var cut = Render<PractitionerDirectoryPage>();
        cut.Find(".dms-trigger").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-row")));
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
        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pd-section .pd-row").Count));
        var rows = cut.FindAll(".pd-section .pd-row");
        // #3720 — the FRONT DOOR, not the schedule. This assertion read "/s/{slug}/classes" until the
        // row was repointed: the bare route did not exist when this section shipped, #3629 built it,
        // and nothing repointed the row — so every listed studio skipped the page that says what the
        // studio is, and the only route to its published content pages with it.
        Assert.Equal("/s/sunrise-yoga", rows[0].GetAttribute("href"));
        Assert.Equal("/s/riverside-pilates", rows[1].GetAttribute("href"));
        // A studio with no locality set shows only its name — the row must not blow up or show an
        // empty <span>.
        Assert.Single(cut.FindAll(".pd-row-loc"));
    }

    // #5490 — a studio row carries its own avatar, squircle-clad (component-canon §6: place, not
    // person), same shape as the practitioner row's own RowAvatar test above. A logo-less studio must
    // render the generated initial, never an empty box.
    [Fact]
    public void Studios_RowAvatar_WithALogo_RendersThePhoto_WithoutOneRendersTheInitial()
    {
        _discover.Results = [];
        _studios.Items =
        [
            new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv", "t.logo123"),
            new StudioDirectoryListItemDto("Riverside Pilates", "riverside-pilates", null),
        ];

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() =>
        {
            var slots = cut.FindAll(".pd-section .pd-row-av");
            Assert.Equal(2, slots.Count);

            Assert.Contains("pd-row-av--sq", slots[0].GetAttribute("class"));
            var photoSlot = slots[0];
            var img = photoSlot.QuerySelector("image");
            Assert.NotNull(img);
            Assert.Equal("/media/t.logo123", img!.GetAttribute("href"));
            Assert.Null(photoSlot.QuerySelector("text"));

            Assert.Contains("pd-row-av--sq", slots[1].GetAttribute("class"));
            var initialSlot = slots[1];
            Assert.Null(initialSlot.QuerySelector("image"));
            Assert.Equal("R", initialSlot.QuerySelector("text")!.TextContent);
        });
    }

    [Fact]
    public void Studios_Empty_ShowsItsOwnMessage_NoActionOffered()
    {
        _discover.Results = [];
        _studios.Items = [];

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = Render<PractitionerDirectoryPage>();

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
        var cut = Render<PractitionerDirectoryPage>();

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
        var cut = Render<PractitionerDirectoryPage>();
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

        var cut = Render<PractitionerDirectoryPage>();

        // #6716 — an OptionPicker: a leading «All» chip, then one per locality.
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pd-city .opt-chip").Count));
        Assert.Equal("Kyiv", cut.FindAll(".pd-city .opt-chip")[1].TextContent.Trim());
        Assert.Equal("Lviv", cut.FindAll(".pd-city .opt-chip")[2].TextContent.Trim());
    }

    [Fact]
    public void NoLocalities_RendersNoLocationFilterRow()
    {
        _studios.Localities = [];

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-filter")));
        Assert.Empty(cut.FindAll(".pd-city"));
    }

    [Fact]
    public void LocationFilter_IsCarriedInTheUrl_AndReachesTheOpenFeed()
    {
        _studios.Localities = ["Kyiv", "Lviv"];

        var cut = Render<PractitionerDirectoryPage>();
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
        var cut = Render<PractitionerDirectoryPage>();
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
        var cut = Render<PractitionerDirectoryPage>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-search-input")));

        cut.Find(".pd-search-input").Change("  Olena ");

        cut.WaitForAssertion(() => Assert.Contains("q=Olena", Navigation.Uri));
        Assert.Equal("Olena", _discover.LastNameContains);
    }

    [Fact]
    public void NameSearch_DirectLoad_PrefillsTheField_AndFiltersFromTheFirstRead()
    {
        Navigation.NavigateTo("/practitioners?q=Olena");

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Equal("Olena", _discover.LastNameContains));
        Assert.Equal("Olena", cut.Find(".pd-search-input").GetAttribute("value"));
    }

    [Fact]
    public void NameSearch_Emptied_DropsTheParameter()
    {
        Navigation.NavigateTo("/practitioners?q=Olena");
        var cut = Render<PractitionerDirectoryPage>();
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

        var cut = Render<PractitionerDirectoryPage>();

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

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pd-city .opt-seg .opt-chip").Count));
        Assert.Equal("true", cut.FindAll(".pd-city .opt-chip")[1].GetAttribute("aria-checked"));
        Assert.Single(cut.FindAll(".pd-city .opt-seg-line"));
        Assert.Empty(cut.FindAll(".pd-city .opt-chip svg"));
    }

    // #6675 — every row states what a click does, and the row itself stays the one link.
    [Fact]
    public void Rows_CarryADecorativeChevron_NoTextLabel_InsideTheSingleLink()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(PractitionerRows(cut)));
        var person = PractitionerRows(cut).Single();
        Assert.Equal("a", person.TagName.ToLowerInvariant());
        var go = person.QuerySelector(".pd-row-go")!;
        Assert.Equal("true", go.GetAttribute("aria-hidden"));
        Assert.NotNull(go.QuerySelector("svg"));
        Assert.True(string.IsNullOrWhiteSpace(go.TextContent));

        Assert.Empty(person.QuerySelectorAll("a, button"));
    }

    [Fact]
    public void StudioRow_CarriesADecorativeChevron_NoTextLabel()
    {
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv")];

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-section .pd-row")));
        var go = cut.Find(".pd-section .pd-row .pd-row-go");
        Assert.Equal("true", go.GetAttribute("aria-hidden"));
        Assert.True(string.IsNullOrWhiteSpace(go.TextContent));
    }

    // #6675 — the filtered-empty state names the filters that are actually active, and only those.
    [Fact]
    public void NoResults_WithFilters_NamesTheFiltersToRelax_AndOnlyThoseActive()
    {
        _discover.Results = [];
        _studios.Localities = ["Kyiv"];
        Navigation.NavigateTo("/practitioners?q=Zzz&locality=Kyiv");

        var cut = Render<PractitionerDirectoryPage>();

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
        var cut = Render<PractitionerDirectoryPage>();
        cut.WaitForAssertion(() => Assert.Single(ResultKeys(cut)));

        ResultKeys(cut).Single().Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("q=", Navigation.Uri));
    }

    [Fact]
    public void CityFromTheUrl_IsMatchedToItsOption_CaseInsensitively()
    {
        _studios.Localities = ["Kyiv", "Lviv"];
        Navigation.NavigateTo("/practitioners?locality=kyiv");

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pd-city .opt-chip").Count));
        Assert.Equal("true", cut.FindAll(".pd-city .opt-chip")[1].GetAttribute("aria-checked"));
    }

    [Fact]
    public void CityNotInTheOptionList_IsNotAFilter_AndThePickerSaysSo()
    {
        _studios.Localities = ["Kyiv", "Lviv"];
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];
        Navigation.NavigateTo("/practitioners?locality=Nowhere");

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(PractitionerRows(cut)));
        Assert.Null(_discover.LastLocality);
        Assert.Equal("true", cut.FindAll(".pd-city .opt-chip")[0].GetAttribute("aria-checked")); // «All»
    }

    [Fact]
    public void SingleLocality_StillRendersAsAFilter_NotAStaticLine()
    {
        _studios.Localities = ["Kyiv"];

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pd-city .opt-chip").Count));
        Assert.Empty(cut.FindAll(".pd-city .op-static"));
    }

    [Fact]
    public void AllChip_ClearsTheCity()
    {
        _studios.Localities = ["Kyiv"];

        Navigation.NavigateTo("/practitioners?locality=Kyiv");
        var cut = Render<PractitionerDirectoryPage>();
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
        var cut = Render<PractitionerDirectoryPage>();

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
        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-section .pd-key")));
        Assert.DoesNotContain("No studios have opened", cut.Find(".pd-section .pd-note").TextContent);
    }

    // ---- #6706 — two feeds, one ring --------------------------------------------------------------

    [Fact]
    public void DefaultFeed_IsTeachers_ReadsNoStudios_AndRingNamesBothFeeds()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(PractitionerRows(cut)));
        Assert.Empty(_studios.AddressLocalityCallHistory);
        Assert.Empty(cut.FindAll(".pd-section"));
        Assert.Contains("Instructors", cut.Find(".fr-active").TextContent);
        Assert.Contains("Learning spaces", cut.Find(".fr-peek").TextContent);
        Assert.NotEmpty(cut.FindAll(".pd-search"));
        Assert.NotEmpty(cut.FindAll(".pd-filter"));
    }

    [Fact]
    public void StudiosFeed_ReadsNoPractitioners_AndCarriesCityOnly()
    {
        _studios.Localities = ["Kyiv"];
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv")];

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-section .pd-row")));
        Assert.Equal(0, _discover.LastPageSize);
        Assert.Empty(PractitionerRows(cut));
        Assert.Empty(cut.FindAll(".pd-search"));
        Assert.Empty(cut.FindAll(".pd-filter"));
        Assert.Equal(2, cut.FindAll(".pd-city .opt-chip").Count); // «All» + Kyiv
        Assert.Contains("Learning spaces", cut.Find(".fr-active").TextContent);
    }

    // ---- #6720 — phone-only filter toggle, per-feed epilogue -------------------------------------

    // Collapsed is the default on EVERY load (spec → Filters collapse on a phone); whether that hides
    // anything is CSS's call (max-width: 640px), so what is asserted here is the state the CSS reads.
    [Fact]
    public void FilterBar_StartsCollapsed_AndTheToggleOpensAndClosesIt()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = Render<PractitionerDirectoryPage>();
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
        var cut = Render<PractitionerDirectoryPage>();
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

        var cut = Render<PractitionerDirectoryPage>();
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
        var cut = Render<PractitionerDirectoryPage>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-section .pd-row")));

        Assert.Equal("Kyiv", cut.Find(".pd-filters-sum").TextContent);
    }

    [Fact]
    public void StudiosFeed_WithNoLocalities_KeepsTheBarOnlyForTheAmenityFilter()
    {
        // Until #7666 the spaces bar was the city picker alone, so no listable locality meant no bar to toggle.
        // It now also carries the amenity filter: the bar stays, and the city picker is still absent.
        _studios.Localities = [];

        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = Render<PractitionerDirectoryPage>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-section .pd-row")));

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
        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-section .pd-row")));
        Assert.Equal(
            "/account/sign-in?mode=register&intent=host",
            cut.Find(".pd-forprac a").GetAttribute("href"));
        Assert.Single(cut.FindAll(".pd-forprac a"));
    }

    [Fact]
    public void UnknownFeedValue_BehavesAsTheTeachersFeed()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        Navigation.NavigateTo("/practitioners?feed=nonsense");
        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(PractitionerRows(cut)));
        Assert.Empty(_studios.AddressLocalityCallHistory);
    }

    [Fact]
    public void RingPeek_SwitchesToStudios_KeepingEveryFilter()
    {
        Navigation.NavigateTo("/practitioners?q=Olena&locality=Kyiv&disciplines=Vinyasa");
        var cut = Render<PractitionerDirectoryPage>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fr-peek")));

        cut.Find(".fr-peek").Click();

        cut.WaitForAssertion(() => Assert.Contains("feed=studios", Navigation.Uri));
        Assert.Contains("q=Olena", Navigation.Uri);
        Assert.Contains("locality=Kyiv", Navigation.Uri);
        Assert.Contains("disciplines=Vinyasa", Navigation.Uri);
    }

    [Fact]
    public void RingPeek_BackToTeachers_DropsOnlyTheFeedParameter()
    {
        Navigation.NavigateTo("/practitioners?feed=studios&q=Olena&locality=Kyiv");
        var cut = Render<PractitionerDirectoryPage>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fr-peek")));

        cut.Find(".fr-peek").Click();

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
        var cut = Render<PractitionerDirectoryPage>();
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
        var cut = Render<PractitionerDirectoryPage>();
        cut.WaitForAssertion(() => Assert.Single(ResultKeys(cut)));

        ResultKeys(cut).Single().Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("locality=", Navigation.Uri));
        Assert.DoesNotContain("disciplines=", Navigation.Uri);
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
        public int LastPageSize { get; private set; }
        public IReadOnlyList<string>? LastElements { get; private set; }
        public IReadOnlyList<string>? LastDisciplines { get; private set; }
        public string? LastLocality { get; private set; }
        public string? LastNameContains { get; private set; }

        public Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
            IReadOnlyList<string>? elements, IReadOnlyList<string>? disciplines, string? locality, string? nameContains, int pageSize, CancellationToken ct)
        {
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
        public List<string?> AddressLocalityCallHistory { get; } = [];

        public Task<(IReadOnlyList<StudioDirectoryListItemDto> Items, bool HasMore)> GetListableStudiosAsync(
            int take, CancellationToken cancellationToken, string? addressLocality = null,
            IReadOnlyList<string>? amenityKeys = null)
        {
            LastTake = take;
            LastAmenityKeys = amenityKeys;
            LastAddressLocality = addressLocality;
            AddressLocalityCallHistory.Add(addressLocality);

            if (Throws is not null)
                throw Throws;

            return Task.FromResult((Items, HasMore));
        }

        public Task<IReadOnlyList<string>> GetListableLocalitiesAsync(CancellationToken cancellationToken)
            => Task.FromResult(Localities);

        public Task<IReadOnlyList<TenantId>> GetListableTenantIdsAsync(string addressLocality, CancellationToken cancellationToken)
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

        public Task<string> SetAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken ct)
            => throw new NotSupportedException();

        public Task ClearAsync(PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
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
