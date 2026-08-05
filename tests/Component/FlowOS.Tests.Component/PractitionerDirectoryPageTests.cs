using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #3599 — the public practitioner directory. Assertions are structural (selectors, hrefs, the
// pageSize the page actually asked for) rather than copy-based: the test assembly carries no resx,
// so IStringLocalizer echoes the key, and asserting on echoed keys would test the localizer.
public sealed class PractitionerDirectoryPageTests : FlowOSTestContext
{
    private readonly FakeDiscoverClient _discover = new();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public PractitionerDirectoryPageTests()
    {
        Services.AddSingleton<IDisciplineTaxonomyReader>(new StubTaxonomyReader());
        Services.AddSingleton<IDiscoverClient>(_discover);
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

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pd-row").Count));
        Assert.Equal("/p/olena-kravets", cut.FindAll(".pd-row")[0].GetAttribute("href"));
        Assert.Equal("/p/andriy-bondar", cut.FindAll(".pd-row")[1].GetAttribute("href"));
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

        Navigation.NavigateTo("/practitioners?element=Wood");
        var cut = Render<PractitionerDirectoryPage>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pd-chip")));
        var elementChips = cut.FindAll(".pd-chip").Take(5).ToList();

        Assert.Equal("true", elementChips[0].GetAttribute("aria-pressed"));   // Wood
        Assert.Equal("false", elementChips[1].GetAttribute("aria-pressed"));  // Fire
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

        Navigation.NavigateTo("/practitioners?element=Fire");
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
        exactlyFull.WaitForAssertion(() => Assert.Equal(24, exactlyFull.FindAll(".pd-row").Count));
        Assert.Empty(exactlyFull.FindAll(".pd-more"));

        _discover.Results = [.. Enumerable.Range(0, 25).Select(i => Result($"P{i}", $"p{i}", ("Vinyasa", "Wood")))];
        var overfull = Render<PractitionerDirectoryPage>();

        overfull.WaitForAssertion(() => Assert.Single(overfull.FindAll(".pd-more")));
        // The 25th row was the probe, not content — it must not be rendered.
        Assert.Equal(24, overfull.FindAll(".pd-row").Count);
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

    [Fact]
    public void ElementFilter_IsCarriedInTheUrl_AndReachesTheQuery()
    {
        _discover.Results = [Result("Andriy Bondar", "andriy-bondar", ("Qigong", "Fire"))];

        var cut = Render<PractitionerDirectoryPage>();
        cut.WaitForAssertion(() => Assert.Equal(5, cut.FindAll(".pd-chip").Count));

        cut.FindAll(".pd-chip")[1].Click();

        // A filtered directory is a shareable address, not hidden component state.
        cut.WaitForAssertion(() => Assert.Contains("element=Fire", Navigation.Uri));
        Assert.Equal(["Fire"], _discover.LastElements);
    }

    [Fact]
    public void SelectingAnElement_RevealsOnlyThatElementsDisciplines()
    {
        _discover.Results = [];

        Navigation.NavigateTo("/practitioners?element=Wood");
        var cut = Render<PractitionerDirectoryPage>();

        // 5 element chips + the 2 Wood disciplines the stub taxonomy carries (Fire's is not shown).
        cut.WaitForAssertion(() => Assert.Equal(7, cut.FindAll(".pd-chip").Count));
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

        public Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
            IReadOnlyList<string>? elements, IReadOnlyList<string>? disciplines, int pageSize, CancellationToken ct)
        {
            LastElements = elements;
            LastDisciplines = disciplines;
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
}
