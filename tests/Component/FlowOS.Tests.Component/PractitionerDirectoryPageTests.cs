using System.Globalization;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Platform;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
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

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    // #3610 — the Studios section reuses the same `.pd-row` class as Practitioners (same row shape by
    // design), so a plain `.pd-row` count now includes both sections. Every PRE-#3610 assertion means
    // "practitioner rows" specifically; this scopes to that.
    private static IReadOnlyList<AngleSharp.Dom.IElement> PractitionerRows(IRenderedComponent<PractitionerDirectoryPage> cut) =>
        [.. cut.FindAll(".pd-row").Where(e => e.Closest(".pd-section") is null)];

    public PractitionerDirectoryPageTests()
    {
        Services.AddSingleton<IDisciplineTaxonomyReader>(new StubTaxonomyReader());
        Services.AddSingleton<IDiscoverClient>(_discover);
        Services.AddSingleton<IPublicStudioDirectoryClient>(_studios);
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

    // Regression guard. `aria-pressed="@someBool"` compiles, renders, and is WRONG: Blazor emits a
    // valueless `aria-pressed` for true and drops the attribute for false, so the CSS
    // `[aria-pressed="true"]` never matches and the selected chip is invisible — while a screen
    // reader gets an invalid value. Asserting the literal rendered string is the only form of this
    // test that can fail; asserting the C# predicate passes either way.
    [Fact]
    public void SelectedChip_RendersLiteralAriaPressedTrue_AndUnselectedRendersFalse()
    {
        _discover.Results = [];

        Navigation.NavigateTo("/practitioners?disciplines=Vinyasa");
        var cut = Render<PractitionerDirectoryPage>();

        // Stub taxonomy order: Vinyasa, Flow, Qigong.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-chip")));
        var chips = cut.FindAll(".pd-chip").ToList();

        Assert.Equal("true", chips[0].GetAttribute("aria-pressed"));   // Vinyasa
        Assert.Equal("false", chips[1].GetAttribute("aria-pressed"));  // Flow
    }

    [Fact]
    public void NoResults_WithoutAFilter_OffersNoAction()
    {
        _discover.Results = [];

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-note")));
        // Nothing a visitor can do about an empty platform — so nothing is offered.
        Assert.Empty(cut.FindAll(".pd-key"));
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

        filtered.WaitForAssertion(() => Assert.Single(filtered.FindAll(".pd-key")));
        Assert.NotEqual(unfilteredNote, filtered.Find(".pd-note").TextContent);
    }

    [Fact]
    public void SearchFailure_ShowsFriendlyMessage_NotRawExceptionText()
    {
        _discover.Throws = new InvalidOperationException("practitioner.search_unavailable");

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=alert]")));
        Assert.DoesNotContain("practitioner.search_unavailable", cut.Markup);
        // The error is recoverable in place: the retry key re-runs the same query.
        Assert.Single(cut.FindAll(".pd-key"));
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

    // #4007 — the filter is one flat, colour-grouped discipline list now (no element tier): picking a
    // discipline chip directly reaches the query, with no element predicate at all.
    [Fact]
    public void DisciplineFilter_IsCarriedInTheUrl_AndReachesTheQuery()
    {
        _discover.Results = [Result("Andriy Bondar", "andriy-bondar", ("Qigong", "Fire"))];

        var cut = Render<PractitionerDirectoryPage>();
        // Stub taxonomy: Vinyasa, Flow, Qigong — 3 chips, no element tier.
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pd-chip").Count));

        cut.FindAll(".pd-chip")[2].Click(); // Qigong

        // A filtered directory is a shareable address, not hidden component state.
        cut.WaitForAssertion(() => Assert.Contains("disciplines=Qigong", Navigation.Uri));
        Assert.Null(_discover.LastElements);
        Assert.Equal(["Qigong"], _discover.LastDisciplines);
    }

    // #4007 — the Wu Xing element system must never surface as visible text or an ARIA label
    // (docs/product/avatar-nebula-ring.md § Wu Xing suppression rule). The search field narrows the
    // same flat chip list client-side; it carries no element vocabulary either.
    [Fact]
    public void SearchField_NarrowsTheDisciplineChipList_ByNameOnly()
    {
        _discover.Results = [];

        var cut = Render<PractitionerDirectoryPage>();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pd-chip").Count));

        var search = cut.Find(".pd-search input");
        search.Input("Qi");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-chip")));
        Assert.Equal("Qigong", cut.Find(".pd-chip").TextContent.Trim());
    }

    // Caught in review: the chip shows the RESOLVED (localized) name, so the search must match against
    // that, not the raw taxonomy Name — otherwise a uk-UA visitor cannot search for the exact text they
    // see on screen (same shape as DisciplineDisplayName.Resolve powering the chip label itself).
    [Fact]
    public void SearchField_MatchesTheLocalizedName_NotOnlyTheRawTaxonomyName()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            _discover.Results = [];

            var cut = Render<PractitionerDirectoryPage>();
            cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pd-chip").Count));

            // StubTaxonomyReader's Qigong carries NameUk "Цигун" — the text the chip itself renders.
            cut.Find(".pd-search input").Input("Цигун");

            cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-chip")));
            Assert.Equal("Цигун", cut.Find(".pd-chip").TextContent.Trim());
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    // No element name (Wood/Fire/Earth/Metal/Water) may appear anywhere in the rendered markup —
    // colour is the only element signal (regression guard for #4007).
    [Fact]
    public void Markup_NeverExposesAnElementName()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-row")));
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

    [Fact]
    public void Studios_Empty_ShowsItsOwnMessage_NoActionOffered()
    {
        _discover.Results = [];
        _studios.Items = [];

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-section .pd-note")));
        Assert.Empty(cut.FindAll(".pd-section .pd-key"));
    }

    [Fact]
    public void Studios_Error_IsIndependentOfPractitionersState()
    {
        _discover.Results = [Result("Olena Kravets", "olena-kravets", ("Vinyasa", "Wood"))];
        _studios.Throws = new InvalidOperationException("studio.directory_unavailable");

        var cut = Render<PractitionerDirectoryPage>();

        // Practitioners still rendered despite the Studios section failing.
        cut.WaitForAssertion(() => Assert.Single(PractitionerRows(cut)));
        Assert.Single(cut.FindAll(".pd-section [role=alert]"));
        Assert.DoesNotContain("studio.directory_unavailable", cut.Markup);
        Assert.Single(cut.FindAll(".pd-section .pd-key"));
    }

    [Fact]
    public void Studios_ShowMore_GrowsTheRequestedWindow()
    {
        _discover.Results = [];
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv")];
        _studios.HasMore = true;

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

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pd-location .pd-chip").Count));
        Assert.Equal("Kyiv", cut.FindAll(".pd-location .pd-chip")[0].TextContent.Trim());
        Assert.Equal("Lviv", cut.FindAll(".pd-location .pd-chip")[1].TextContent.Trim());
    }

    [Fact]
    public void NoLocalities_RendersNoLocationFilterRow()
    {
        _studios.Localities = [];

        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-filter")));
        Assert.Empty(cut.FindAll(".pd-location"));
    }

    [Fact]
    public void LocationFilter_IsCarriedInTheUrl_AndReachesBothSections()
    {
        _studios.Localities = ["Kyiv", "Lviv"];

        var cut = Render<PractitionerDirectoryPage>();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pd-location .pd-chip").Count));

        cut.FindAll(".pd-location .pd-chip")[0].Click(); // Kyiv

        cut.WaitForAssertion(() => Assert.Contains("locality=Kyiv", Navigation.Uri));
        Assert.Equal("Kyiv", _discover.LastLocality);
        Assert.Equal("Kyiv", _studios.LastAddressLocality);
    }

    [Fact]
    public void SelectedLocationChip_ClickedAgain_Clears()
    {
        _studios.Localities = ["Kyiv"];

        Navigation.NavigateTo("/practitioners?locality=Kyiv");
        var cut = Render<PractitionerDirectoryPage>();
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find(".pd-location .pd-chip").GetAttribute("aria-pressed")));

        cut.Find(".pd-location .pd-chip").Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("locality=", Navigation.Uri));
        Assert.Null(_discover.LastLocality);
    }

    [Fact]
    public void DirectLoad_WithLocalityInUrl_SkipsTheUnfilteredFlash()
    {
        _studios.Localities = ["Kyiv"];
        _studios.Items = [new StudioDirectoryListItemDto("Sunrise Yoga Studio", "sunrise-yoga", "Kyiv")];

        Navigation.NavigateTo("/practitioners?locality=Kyiv");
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

        Navigation.NavigateTo("/practitioners?locality=Kyiv");
        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-section .pd-key")));
        Assert.DoesNotContain("No studios have opened", cut.Find(".pd-section .pd-note").TextContent);
    }

    [Fact]
    public void ClearFilter_FromEmptyState_ClearsBothDisciplineAndLocation()
    {
        _discover.Results = [];
        _studios.Localities = ["Kyiv"];

        Navigation.NavigateTo("/practitioners?disciplines=Qigong&locality=Kyiv");
        var cut = Render<PractitionerDirectoryPage>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pd-key")));

        cut.Find(".pd-key").Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("locality=", Navigation.Uri));
        Assert.DoesNotContain("disciplines=", Navigation.Uri);
    }

    private static PractitionerSearchResultReadModel Result(
        string displayName, string slug, params (string Name, string Element)[] disciplines) =>
        new(Guid.NewGuid(), displayName, slug,
            [.. disciplines.Select(d => new DisciplineSearchItemDto(d.Name, d.Element))]);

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

        public Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
            IReadOnlyList<string>? elements, IReadOnlyList<string>? disciplines, string? locality, int pageSize, CancellationToken ct)
        {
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
        public List<string?> AddressLocalityCallHistory { get; } = [];

        public Task<(IReadOnlyList<StudioDirectoryListItemDto> Items, bool HasMore)> GetListableStudiosAsync(
            int take, CancellationToken cancellationToken, string? addressLocality = null)
        {
            LastTake = take;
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
}
