using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Web.Localization;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #3331 — the taxonomy's Name is the persisted slug and the filter/matching key; DisplayName resolves
// only what a user reads. This suite guards the two must-nevers: slug lookup must not depend on which
// display name is showing, and an entry with no translation must still render (fall back to Name).
public sealed class DisciplineDisplayNameTests
{
    private static readonly DisciplineTaxonomyEntry Hatha = new("Hatha", "Earth", "Хатха");
    private static readonly DisciplineTaxonomyEntry Untranslated = new("Bikram", "Fire");
    private static readonly IReadOnlyList<DisciplineTaxonomyEntry> Taxonomy = [Hatha, Untranslated];

    [Fact]
    public void Resolve_ReturnsUkrainianName_UnderUkrainianCulture()
    {
        RunUnder("uk", () => Assert.Equal("Хатха", DisciplineDisplayName.Resolve(Hatha)));
    }

    [Fact]
    public void Resolve_ReturnsEnglishName_UnderNonUkrainianCulture()
    {
        RunUnder("en", () => Assert.Equal("Hatha", DisciplineDisplayName.Resolve(Hatha)));
    }

    [Fact]
    public void Resolve_FallsBackToName_WhenNoTranslationExists()
    {
        RunUnder("uk", () => Assert.Equal("Bikram", DisciplineDisplayName.Resolve(Untranslated)));
    }

    [Fact]
    public void Resolve_BySlug_FindsTheEntryRegardlessOfDisplayLanguage()
    {
        RunUnder("uk", () => Assert.Equal("Хатха", DisciplineDisplayName.Resolve("Hatha", Taxonomy)));
        RunUnder("en", () => Assert.Equal("Hatha", DisciplineDisplayName.Resolve("Hatha", Taxonomy)));
    }

    // The must-never: a slug lookup keyed by the ENGLISH persisted value must still resolve even while
    // the UI is rendering the Ukrainian display name — matching/filtering must never key off DisplayName.
    [Fact]
    public void Resolve_BySlug_DoesNotRequireTheDisplayNameAsTheLookupKey()
    {
        RunUnder("uk", () =>
        {
            Assert.Equal("Хатха", DisciplineDisplayName.Resolve("Hatha", Taxonomy));
            Assert.Equal("Хатха", DisciplineDisplayName.Resolve("hatha", Taxonomy)); // case-insensitive slug match
        });
    }

    [Fact]
    public void Resolve_BySlug_FallsBackToTheSlugItself_WhenUnknown()
    {
        RunUnder("uk", () => Assert.Equal("Unknown Discipline", DisciplineDisplayName.Resolve("Unknown Discipline", Taxonomy)));
    }

    private static void RunUnder(string cultureName, Action assertion)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultureName);
            assertion();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }
}
