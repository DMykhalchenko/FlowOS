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

    private static SitemapEntry Entry(string path) => new(path, "weekly", "0.5");

    [Fact]
    public void Renders_one_url_element_per_entry()
    {
        var xml = SitemapGenerator.Build(BaseUrl, [Entry("/"), Entry("/practitioners"), Entry("/s/yoga")]);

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

    [Fact]
    public void Carries_the_changefreq_and_priority_of_each_entry()
    {
        var xml = SitemapGenerator.Build(BaseUrl, [new SitemapEntry("/s/yoga", "daily", "0.8")]);

        Assert.Contains("<changefreq>daily</changefreq>", xml);
        Assert.Contains("<priority>0.8</priority>", xml);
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
}
