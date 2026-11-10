// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Web.SEO;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #9977, baseline §5 — the platform as an entity on the landing (Organization + WebSite, both spellings of the name, no SearchAction, no sameAs) and a content page as an Article.
public sealed class PlatformAndArticleJsonLdTests
{
    private const string Origin = "https://flowos.in.ua";

    private static JsonLdSchemas.ArticleFacts Facts(
        string headline = "Правила залу", string? author = "Простір Ко", bool person = false,
        DateTimeOffset? published = null, DateTimeOffset? modified = null) =>
        new(headline, "Як ми працюємо", Origin + "/pages/prostir/rules", Origin + "/brand/og-default.png", published, modified, author, author is null ? null : Origin + "/s/prostir", person);

    [Fact]
    public void TheOrganizationNamesThePlatformBothWays_AndCarriesTheLogo_WithoutSameAs()
    {
        var org = JsonDocument.Parse(JsonLdSchemas.Organization(Origin, Origin + "/apple-touch-icon.png")).RootElement;

        Assert.Equal("Organization", org.GetProperty("@type").GetString());
        Assert.Equal("FlowOS", org.GetProperty("name").GetString());
        Assert.Equal("Flow OS", org.GetProperty("alternateName").GetString());
        Assert.Equal(Origin + "/", org.GetProperty("url").GetString());
        Assert.Equal(Origin + "/apple-touch-icon.png", org.GetProperty("logo").GetString());
        Assert.Equal(Origin + "/#organization", org.GetProperty("@id").GetString());
        Assert.False(org.TryGetProperty("sameAs", out _));
    }

    [Fact]
    public void TheWebSiteHasBothNames_PointsAtTheOrganization_AndHasNoSearchAction()
    {
        var site = JsonDocument.Parse(JsonLdSchemas.WebSite(Origin)).RootElement;

        Assert.Equal("WebSite", site.GetProperty("@type").GetString());
        Assert.Equal("FlowOS", site.GetProperty("name").GetString());
        Assert.Equal("Flow OS", site.GetProperty("alternateName").GetString());
        Assert.Equal(Origin + "/#organization", site.GetProperty("publisher").GetProperty("@id").GetString());
        Assert.False(site.TryGetProperty("potentialAction", out _));
    }

    [Fact]
    public void AnArticleCarriesItsDatesInUtc_AndItsAuthorAsAnOrganization()
    {
        var article = JsonDocument.Parse(JsonLdSchemas.Article(Facts(
            published: new DateTimeOffset(2026, 11, 1, 12, 30, 0, TimeSpan.FromHours(2)),
            modified: new DateTimeOffset(2026, 11, 5, 9, 0, 0, TimeSpan.Zero)))).RootElement;

        Assert.Equal("Article", article.GetProperty("@type").GetString());
        Assert.Equal("Правила залу", article.GetProperty("headline").GetString());
        Assert.Equal("2026-11-01T10:30:00Z", article.GetProperty("datePublished").GetString());
        Assert.Equal("2026-11-05T09:00:00Z", article.GetProperty("dateModified").GetString());
        var author = article.GetProperty("author");
        Assert.Equal("Organization", author.GetProperty("@type").GetString());
        Assert.Equal("Простір Ко", author.GetProperty("name").GetString());
        Assert.Equal(Origin + "/s/prostir", author.GetProperty("url").GetString());
    }

    [Fact]
    public void APracticitionersArticleNamesAPerson()
    {
        var article = JsonDocument.Parse(JsonLdSchemas.Article(Facts(author: "Анна Коваль", person: true))).RootElement;

        Assert.Equal("Person", article.GetProperty("author").GetProperty("@type").GetString());
    }

    [Fact]
    public void WithNoDatesAndNoAuthor_NothingIsInvented()
    {
        var article = JsonDocument.Parse(JsonLdSchemas.Article(Facts(author: null))).RootElement;

        Assert.False(article.TryGetProperty("datePublished", out _));
        Assert.False(article.TryGetProperty("dateModified", out _));
        Assert.False(article.TryGetProperty("author", out _));
    }

    [Fact]
    public void ALongHeadlineIsCutAtSchemaOrgsLimit()
    {
        var article = JsonDocument.Parse(JsonLdSchemas.Article(Facts(headline: new string('а', 300)))).RootElement;

        var headline = article.GetProperty("headline").GetString()!;
        Assert.True(headline.Length <= JsonLdSchemas.MaxHeadlineLength);
        Assert.EndsWith("…", headline);
    }
}
