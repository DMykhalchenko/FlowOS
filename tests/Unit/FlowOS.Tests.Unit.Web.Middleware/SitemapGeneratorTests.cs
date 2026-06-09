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
        var xml = SitemapGenerator.Build(BaseUrl + "/", [], []);

        Assert.DoesNotContain("//sitemap.xml", xml);
        Assert.Contains($"{BaseUrl}/s/", SitemapGenerator.Build(BaseUrl + "/", ["slug"], []));
    }
}
