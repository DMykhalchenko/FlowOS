using System.Globalization;
using FlowOS.Web.Help;
using Xunit;

namespace FlowOS.Tests.Component.Help;

public sealed class HelpCatalogueTests
{
    private static readonly EmbeddedHelpCatalogue Catalogue = new(typeof(FlowOS.Web.Help.HelpArticle).Assembly);

    [Fact]
    public void Embedded_EveryArticleFileParses()
    {
        Assert.Empty(Catalogue.Failed);
        Assert.NotEmpty(Catalogue.All);
    }

    [Fact]
    public void Find_ReturnsTheArticleBySlug_AndNullForAnUnknownOne()
    {
        Assert.Equal("Як створити серію занять", Catalogue.Find("create-series")?.Title);
        Assert.Null(Catalogue.Find("no-such-article"));
    }

    [Fact]
    public void Search_MatchesEveryWordAgainstTitleSectionAndSteps_IgnoringCase()
    {
        Assert.Contains(Catalogue.Search("СЕРІЮ"), a => a.Slug == "create-series");
        Assert.Contains(Catalogue.Search("розклад серію"), a => a.Slug == "create-series");
        Assert.Contains(Catalogue.Search("дні тижня"), a => a.Slug == "create-series");
        Assert.Contains(Catalogue.Search("telegram"), a => a.Slug == "connect-telegram");
        Assert.DoesNotContain(Catalogue.Search("серію nonexistentword"), a => a.Slug == "create-series");
    }

    [Fact]
    public void Search_WithNoWords_ReturnsEveryArticle()
    {
        Assert.Equal(Catalogue.All.Count, Catalogue.Search("   ").Count);
    }

    // An article of a release flag exists only where the flag is on: not listed, not found by slug or search, and its page has no «?» article. Asked at every read, so turning the flag on needs no new catalogue.
    [Fact]
    public void AnArticleOfAFlagThatIsOff_IsNowhereInTheCatalogue_AndReturnsWhenItIsTurnedOn()
    {
        var on = false;
        var gated = new EmbeddedHelpCatalogue(typeof(FlowOS.Web.Help.HelpArticle).Assembly, name => on && name is "Release.Memberships.Gift" or "Release.Account.SpaceContactSharing");

        Assert.Null(gated.Find("gift-membership"));
        Assert.Null(gated.Find("sell-gift-membership"));
        Assert.Null(gated.Find("student-contacts"));
        Assert.DoesNotContain(gated.All, a => a.Flag is not null);
        Assert.DoesNotContain(gated.Search("подарунок"), a => a.Flag is not null);
        Assert.DoesNotContain(gated.OfRole(HelpRole.Learning), a => a.Slug == "gift-membership");
        Assert.Null(gated.ForRoute("/admin/memberships/plans/new"));
        // The control: the articles of no flag are all still there.
        Assert.Equal(Catalogue.All.Count(a => a.Flag is null), gated.All.Count);
        Assert.NotNull(gated.Find("sell-membership"));

        on = true;

        Assert.NotNull(gated.Find("gift-membership"));
        Assert.NotNull(gated.Find("student-contacts"));
        Assert.Equal("sell-gift-membership", gated.ForRoute("/admin/memberships/plans/new")?.Slug);
        Assert.Contains(gated.Search("подарувати"), a => a.Slug == "gift-membership");
        Assert.Equal(Catalogue.All.Count, gated.All.Count);
    }

    [Fact]
    public void OfRole_ReturnsOnlyThatRole()
    {
        Assert.All(Catalogue.OfRole(HelpRole.Teaching), a => Assert.Equal(HelpRole.Teaching, a.Role));
    }

    // #11449 — a reader scans the index by the title they see. The catalogue's own order is the order of the embedded file names, which are English slugs; `OfRole` and `Search` (the
    // two things the index and the help panel list) read by title, the slug last. The control: the file order is NOT the title order, or this test could not tell the sort from nothing.
    [Fact]
    public void WhatTheIndexLists_ReadsByTitle_NotInTheOrderOfTheFileNames()
    {
        static string[] ByTitle(IEnumerable<HelpArticle> articles) =>
            [.. articles.OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Slug, StringComparer.Ordinal).Select(a => a.Slug)];

        Assert.NotEqual(ByTitle(Catalogue.All), Catalogue.All.Select(a => a.Slug));
        Assert.Equal(ByTitle(Catalogue.All), Catalogue.Search("   ").Select(a => a.Slug));
        foreach (var role in Enum.GetValues<HelpRole>())
            Assert.Equal(ByTitle(Catalogue.All.Where(a => a.Role == role)), Catalogue.OfRole(role).Select(a => a.Slug));
        var found = Catalogue.Search("заняття");
        Assert.True(found.Count > 1);
        Assert.Equal(ByTitle(found), found.Select(a => a.Slug));
    }

    [Theory]
    [InlineData(1, "uk", HelpFormat.PluralForm.One)]
    [InlineData(21, "uk", HelpFormat.PluralForm.One)]
    [InlineData(11, "uk", HelpFormat.PluralForm.Many)]
    [InlineData(2, "uk", HelpFormat.PluralForm.Few)]
    [InlineData(4, "uk", HelpFormat.PluralForm.Few)]
    [InlineData(12, "uk", HelpFormat.PluralForm.Many)]
    [InlineData(5, "uk", HelpFormat.PluralForm.Many)]
    [InlineData(22, "uk", HelpFormat.PluralForm.Few)]
    [InlineData(1, "en", HelpFormat.PluralForm.One)]
    [InlineData(21, "en", HelpFormat.PluralForm.Many)]
    public void Plural_FollowsTheCulturesRule(int n, string culture, HelpFormat.PluralForm expected) =>
        Assert.Equal(expected, HelpFormat.Plural(n, CultureInfo.GetCultureInfo(culture)));

    [Fact]
    public void Date_WritesTheBoardsAbbreviatedMonth()
    {
        Assert.Equal("9 лист. 2026", HelpFormat.Date(new DateOnly(2026, 11, 9), CultureInfo.GetCultureInfo("uk")));
        Assert.Equal("1 січ. 2027", HelpFormat.Date(new DateOnly(2027, 1, 1), CultureInfo.GetCultureInfo("uk")));
        Assert.Equal("9 Nov 2026", HelpFormat.Date(new DateOnly(2026, 11, 9), CultureInfo.GetCultureInfo("en")));
    }
}
