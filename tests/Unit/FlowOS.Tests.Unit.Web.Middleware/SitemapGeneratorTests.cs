using FlowOS.Web.SEO;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

/// <summary>
/// The generator's own contract: render a decided list of entries as a valid sitemap document.
/// </summary>
/// <remarks>
/// Since #3726 it no longer decides anything — it took two lists of slugs and built the paths itself,
/// which is precisely why it could only emit the two URL shapes written into it. What is public is now
/// decided in <c>SitemapEndpoints.HandleAsync</c>, where the predicates live; these tests can therefore
/// only prove the rendering is correct, and deliberately say nothing about the URL SET. That claim needs
/// a database and belongs to <c>SitemapEndpointTests</c> — a distinction worth keeping, because this
/// suite was fully green while the endpoint it covers was answering 500 to every request (#3658).
/// </remarks>
public sealed class SitemapGeneratorTests
{
    private const string BaseUrl = "https://studio.example.com";

    private static SitemapEntry Entry(string path) => new(path, LastModified: null);

    [Fact]
    public void Renders_one_url_element_per_entry()
    {
        var xml = SitemapGenerator.Build(BaseUrl, [Entry("/practitioners"), Entry("/s/yoga"), Entry("/p/anna")]);

        var document = System.Xml.Linq.XDocument.Parse(xml);
        System.Xml.Linq.XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";

        Assert.Equal(3, document.Root!.Elements(ns + "url").Count());
    }

    [Fact]
    public void Prefixes_every_path_with_the_base_url()
    {
        var xml = SitemapGenerator.Build(BaseUrl, [Entry("/s/yoga-studio"), Entry("/p/anna-yoga")]);

        Assert.Contains($"{BaseUrl}/s/yoga-studio", xml);
        Assert.Contains($"{BaseUrl}/p/anna-yoga", xml);
    }

    // #5635 replaced changefreq/priority — the two hints Google states it ignores — with lastmod, which
    // it does not. The pair of tests below is deliberately a pair: one asserts the value is rendered when
    // we have it, the other that NOTHING is rendered when we do not. Only the second one is load-bearing.
    // An empty <lastmod> is a parse error on the one document whose whole job is to be parsed, and an
    // assertion that only ever checks the populated case passes just as happily against `<lastmod></lastmod>`.
    [Fact]
    public void Carries_the_lastmod_of_an_entry_that_has_one()
    {
        var modified = new DateTimeOffset(2026, 9, 14, 8, 30, 0, TimeSpan.FromHours(3));

        var xml = SitemapGenerator.Build(BaseUrl, [new SitemapEntry("/privacy", modified)]);

        // Normalised to UTC: 08:30+03:00 is 05:30Z. A sitemap consumer is entitled to either, but
        // emitting the local offset would make two servers in different zones produce different
        // documents from the same data.
        Assert.Contains("<lastmod>2026-09-14T05:30:00Z</lastmod>", xml);
    }

    [Fact]
    public void Omits_the_lastmod_element_entirely_for_an_entry_without_one()
    {
        var xml = SitemapGenerator.Build(BaseUrl, [new SitemapEntry("/practitioners", LastModified: null)]);

        Assert.DoesNotContain("lastmod", xml, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void No_longer_emits_the_hints_the_crawlers_ignore()
    {
        var xml = SitemapGenerator.Build(BaseUrl, [Entry("/"), new SitemapEntry("/privacy", DateTimeOffset.UtcNow)]);

        Assert.DoesNotContain("changefreq", xml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("priority", xml, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void An_empty_entry_list_still_produces_a_valid_empty_urlset()
    {
        var xml = SitemapGenerator.Build(BaseUrl, []);

        var document = System.Xml.Linq.XDocument.Parse(xml);
        System.Xml.Linq.XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";

        Assert.Empty(document.Root!.Elements(ns + "url"));
    }

    [Fact]
    public void Output_is_valid_sitemap_xml_with_correct_namespace()
    {
        var xml = SitemapGenerator.Build(BaseUrl, [Entry("/")]);

        Assert.Contains("http://www.sitemaps.org/schemas/sitemap/0.9", xml);
        Assert.StartsWith("<?xml", xml.TrimStart());
    }

    [Fact]
    public void Trailing_slash_on_base_url_is_normalised()
    {
        var xml = SitemapGenerator.Build(BaseUrl + "/", [Entry("/s/yoga/classes")]);

        Assert.Contains($"{BaseUrl}/s/yoga/classes", xml);
        Assert.DoesNotContain($"{BaseUrl}//s/yoga/classes", xml);
    }

    // #3658 — the document declared `utf-16` while the endpoint served it as UTF-8 with a UTF-8 content
    // type. `XmlWriter.Create(StringBuilder)` ignores `XmlWriterSettings.Encoding` and takes the
    // declaration from the underlying writer, which for a StringBuilder is UTF-16.
    //
    // The sibling test above asserts `StartsWith("<?xml")` and stayed GREEN throughout, because the shape
    // was never wrong — only the claim inside it. This one asserts the claim.
    [Fact]
    public void Xml_declaration_states_utf8_to_match_the_bytes_that_are_served()
    {
        var xml = SitemapGenerator.Build(BaseUrl, [Entry("/s/yoga"), Entry("/p/anna-yoga")]);

        Assert.Contains("encoding=\"utf-8\"", xml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("utf-16", xml, StringComparison.OrdinalIgnoreCase);
    }

    // ─── DEC-412 item 5: the same alternates the page says, from one builder ─────

    private static readonly System.Xml.Linq.XNamespace Sm = "http://www.sitemaps.org/schemas/sitemap/0.9";
    private static readonly System.Xml.Linq.XNamespace Xhtml = "http://www.w3.org/1999/xhtml";

    private static List<System.Xml.Linq.XElement> Urls(string xml) => [.. System.Xml.Linq.XDocument.Parse(xml).Root!.Elements(Sm + "url")];

    private static string[] AlternatesOf(System.Xml.Linq.XElement url) =>
        [.. url.Elements(Xhtml + "link").Select(l => $"{l.Attribute("hreflang")!.Value} {l.Attribute("href")!.Value}")];

    [Fact]
    public void APageWithAnEnglishVersion_IsTwoAddresses_EachListingBothAndXDefaultIsUkrainian()
    {
        var urls = Urls(SitemapGenerator.Build(BaseUrl, [Entry("/pricing")]));

        Assert.Equal([$"{BaseUrl}/pricing", $"{BaseUrl}/en/pricing"], urls.Select(u => u.Element(Sm + "loc")!.Value));
        string[] expected = [$"uk {BaseUrl}/pricing", $"en {BaseUrl}/en/pricing", $"x-default {BaseUrl}/pricing"];
        Assert.All(urls, u => Assert.Equal(expected, AlternatesOf(u)));
    }

    [Fact]
    public void TheLanding_IsTheRootAndSlashEn()
    {
        var urls = Urls(SitemapGenerator.Build(BaseUrl, [Entry("/")]));

        Assert.Equal([$"{BaseUrl}/", $"{BaseUrl}/en"], urls.Select(u => u.Element(Sm + "loc")!.Value));
    }

    [Theory]
    [InlineData("/s/yoga")]
    [InlineData("/p/anna")]
    [InlineData("/guides/yoga-na-podoli")]
    [InlineData("/practitioners")]
    public void APageWithNoEnglishVersion_IsOneAddress_WithNoAlternate(string path)
    {
        var urls = Urls(SitemapGenerator.Build(BaseUrl, [Entry(path)]));

        var url = Assert.Single(urls);
        Assert.Empty(AlternatesOf(url));
    }

    [Fact]
    public void TheCatalogue_HasAnEnglishVersion_AtEveryLevel()
    {
        var urls = Urls(SitemapGenerator.Build(BaseUrl, [Entry("/classes"), Entry("/classes/kyiv/yoga/podil")]));

        Assert.Equal(
            [$"{BaseUrl}/classes", $"{BaseUrl}/en/classes", $"{BaseUrl}/classes/kyiv/yoga/podil", $"{BaseUrl}/en/classes/kyiv/yoga/podil"],
            urls.Select(u => u.Element(Sm + "loc")!.Value));
    }

    [Fact]
    public void TheEnglishAddressKeepsTheLastModified()
    {
        var when = new DateTimeOffset(2026, 11, 16, 0, 0, 0, TimeSpan.Zero);

        var urls = Urls(SitemapGenerator.Build(BaseUrl, [new SitemapEntry("/privacy", when)]));

        Assert.All(urls, u => Assert.Equal("2026-11-16T00:00:00Z", u.Element(Sm + "lastmod")!.Value));
    }
}
