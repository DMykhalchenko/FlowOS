using FlowOS.Web.SEO;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class SitemapGeneratorTests
{
    private const string BaseUrl = "https://studio.example.com";

    [Fact]
    public void Always_includes_home_url()
    {
        var xml = SitemapGenerator.Build(BaseUrl, [], []);

        Assert.Contains($"{BaseUrl}/", xml);
    }

    [Fact]
    public void Includes_tenant_classes_url_for_each_studio_slug()
    {
        var xml = SitemapGenerator.Build(BaseUrl, ["yoga-studio", "pilates-hub"], []);

        Assert.Contains($"{BaseUrl}/s/yoga-studio/classes", xml);
        Assert.Contains($"{BaseUrl}/s/pilates-hub/classes", xml);
    }

    [Fact]
    public void Includes_practitioner_profile_url_for_each_slug()
    {
        var xml = SitemapGenerator.Build(BaseUrl, [], ["anna-yoga", "boris-pilates"]);

        Assert.Contains($"{BaseUrl}/p/anna-yoga", xml);
        Assert.Contains($"{BaseUrl}/p/boris-pilates", xml);
    }

    [Fact]
    public void Entry_count_matches_one_plus_tenant_plus_practitioner()
    {
        var xml = SitemapGenerator.Build(BaseUrl, ["s1", "s2"], ["p1"]);

        var count = xml.Split("<url>", StringSplitOptions.None).Length - 1;
        Assert.Equal(4, count); // home + 2 studios + 1 practitioner
    }

    [Fact]
    public void Output_is_valid_sitemap_xml_with_correct_namespace()
    {
        var xml = SitemapGenerator.Build(BaseUrl, [], []);

        Assert.Contains("http://www.sitemaps.org/schemas/sitemap/0.9", xml);
        Assert.StartsWith("<?xml", xml.TrimStart());
    }

    [Fact]
    public void Trailing_slash_on_base_url_is_normalised()
    {
        var xml = SitemapGenerator.Build(BaseUrl + "/", ["yoga"], []);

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
        var xml = SitemapGenerator.Build(BaseUrl, ["yoga"], ["anna-yoga"]);

        Assert.Contains("encoding=\"utf-8\"", xml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("utf-16", xml, StringComparison.OrdinalIgnoreCase);
    }

    // The control for the test above: a document that declares the right encoding is worth nothing if it
    // does not parse. Without this, deleting the declaration entirely would satisfy "does not contain
    // utf-16" and still ship a broken sitemap.
    [Fact]
    public void Output_parses_as_xml_and_carries_one_url_element_per_entry()
    {
        var xml = SitemapGenerator.Build(BaseUrl, ["yoga", "pilates"], ["anna-yoga"]);

        var document = System.Xml.Linq.XDocument.Parse(xml);
        System.Xml.Linq.XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";

        // home + two studios + one practitioner
        Assert.Equal(4, document.Root!.Elements(ns + "url").Count());
    }
}
