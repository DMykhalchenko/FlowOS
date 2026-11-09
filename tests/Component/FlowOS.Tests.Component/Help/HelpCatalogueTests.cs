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

    [Fact]
    public void OfRole_ReturnsOnlyThatRole()
    {
        Assert.All(Catalogue.OfRole(HelpRole.Teaching), a => Assert.Equal(HelpRole.Teaching, a.Role));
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
