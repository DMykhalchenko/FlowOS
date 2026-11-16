// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;
using FlowOS.Web.Guides;
using FlowOS.Web.SEO;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// DEC-413 items 3, 6, 8 — the guide's Article says when it was first published and by whom; the page's language is on WebSite, Article and ProfilePage; the Organization carries the channels the footer and /contacts show.
public sealed class PlatformMarkupDec413Tests
{
    private const string Origin = "https://flowos.in.ua";

    private static T InCulture<T>(string culture, Func<T> run)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try { return run(); }
        finally { CultureInfo.CurrentUICulture = previous; }
    }

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static JsonLdSchemas.ArticleFacts Facts(DateTimeOffset? published, string? publisherId) =>
        new("Гід", "Опис", Origin + "/guides/x", Origin + "/i.png", published, new DateTimeOffset(2026, 11, 16, 0, 0, 0, TimeSpan.Zero), "FlowOS", Origin + "/", false, publisherId);

    [Fact]
    public void AGuideArticle_CarriesDatePublished_BesideDateModified_AndThePublisherByTheOrganizationId()
    {
        var article = Parse(JsonLdSchemas.Article(Facts(new DateTimeOffset(2026, 11, 13, 0, 0, 0, TimeSpan.Zero), JsonLdSchemas.OrganizationId(Origin))));

        Assert.Equal("2026-11-13T00:00:00Z", article.GetProperty("datePublished").GetString());
        Assert.Equal("2026-11-16T00:00:00Z", article.GetProperty("dateModified").GetString());
        Assert.Equal(Origin + "/#organization", article.GetProperty("publisher").GetProperty("@id").GetString());
    }

    [Fact]
    public void ArticleWithNoPublicationDate_InventsNone_AndWithNoPublisher_NamesNone()
    {
        var article = Parse(JsonLdSchemas.Article(Facts(null, null)));

        Assert.False(article.TryGetProperty("datePublished", out _));
        Assert.False(article.TryGetProperty("publisher", out _));
    }

    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public void TheLanguageOfThePage_IsOnWebSiteArticleAndProfilePage(string culture)
    {
        Assert.Equal(culture, InCulture(culture, () => Parse(JsonLdSchemas.WebSite(Origin)).GetProperty("inLanguage").GetString()));
        Assert.Equal(culture, InCulture(culture, () => Parse(JsonLdSchemas.Article(Facts(null, null))).GetProperty("inLanguage").GetString()));
        Assert.Equal(culture, InCulture(culture, () => Parse(JsonLdSchemas.ProfilePage(new JsonLdSchemas.PersonFacts("N", Origin + "/p/n", null, null, [], [], []))).GetProperty("inLanguage").GetString()));
    }

    [Fact]
    public void TheOrganization_CarriesTheFootersChannelsAndTheContactsPageData_AndOmitsWhatIsUnset()
    {
        var org = Parse(JsonLdSchemas.Organization(Origin, Origin + "/logo.png",
            ["https://www.linkedin.com/company/flowos-in-ua/", "https://www.facebook.com/flowos.in.ua"],
            new JsonLdSchemas.OrganizationContact("support@flowos.in.ua", null, "https://t.me/flowos_bot")));

        Assert.Equal(2, org.GetProperty("sameAs").GetArrayLength());
        var point = org.GetProperty("contactPoint");
        Assert.Equal("ContactPoint", point.GetProperty("@type").GetString());
        Assert.Equal("support@flowos.in.ua", point.GetProperty("email").GetString());
        Assert.Equal("https://t.me/flowos_bot", point.GetProperty("url").GetString());
        Assert.False(point.TryGetProperty("telephone", out _));

        var bare = Parse(JsonLdSchemas.Organization(Origin, Origin + "/logo.png", [], new JsonLdSchemas.OrganizationContact(null, null, null)));
        Assert.False(bare.TryGetProperty("sameAs", out _));
        Assert.False(bare.TryGetProperty("contactPoint", out _));
    }

    [Fact]
    public void AGuideFileMayStateItsFirstPublication_AndABadDateIsRefused()
    {
        const string File = "---\ntitle: T\ndescription: D\nkicker: K\nfirst_published: 2026-11-13\nupdated: 2026-11-16\nstatus: published\n---\n\nТекст.\n";

        Assert.Equal(new DateOnly(2026, 11, 13), GuideParser.Parse("x", File).FirstPublished);
        Assert.Null(GuideParser.Parse("x", File.Replace("first_published: 2026-11-13\n", string.Empty, StringComparison.Ordinal)).FirstPublished);
        Assert.Throws<FormatException>(() => GuideParser.Parse("x", File.Replace("2026-11-13", "13.11", StringComparison.Ordinal)));
    }
}
