using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Text;
using System.Xml;

namespace FlowOS.Web.SEO;

internal static class SitemapEndpoints
{
    internal static IEndpointRouteBuilder MapSitemapEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/sitemap.xml", HandleAsync).AllowAnonymous();
        return endpoints;
    }

    private static async Task HandleAsync(
        HttpRequest request,
        PlatformDbContext platform,
        PractitionerDbContext practitioner,
        IConfiguration configuration,
        CancellationToken ct)
    {
        var baseUrl = ResolveBaseUrl(request, configuration);

        var tenantSlugs = await platform.Tenants
            .Where(t => t.Status == TenantStatus.Active && t.Slug != string.Empty)
            .Select(t => t.Slug)
            .ToListAsync(ct);

        // #3658 — `Slug` is a value object mapped by a CONVERTER (`slug => slug.Value`,
        // PractitionerProfileConfiguration), so EF maps the property as a whole and cannot translate
        // `p.Slug.Value` inside a predicate or projection: the provider threw and every request to
        // /sitemap.xml answered 500, while robots.txt kept pointing crawlers at it.
        //
        // The property itself translates — it is the column. So the read selects `p.Slug`, and the
        // emptiness guard (defensive: the domain type does not permit a blank slug) runs in memory,
        // over a set that is bounded by the number of public profiles and was being materialised whole
        // anyway. Do not "simplify" this back to `.Where(p => p.Slug.Value != ...)`.
        var practitionerSlugs = (await practitioner.PractitionerProfiles
                .Select(p => p.Slug)
                .ToListAsync(ct))
            .Select(slug => slug.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToList();

        var xml = SitemapGenerator.Build(baseUrl, tenantSlugs, practitionerSlugs);
        request.HttpContext.Response.ContentType = "application/xml; charset=utf-8";
        await request.HttpContext.Response.WriteAsync(xml, ct);
    }

    internal static string ResolveBaseUrl(HttpRequest request, IConfiguration configuration)
    {
        var configured = configuration["Seo:BaseUrl"];
        if (!string.IsNullOrWhiteSpace(configured))
            return configured.TrimEnd('/');
        return $"{request.Scheme}://{request.Host}";
    }
}

internal static class SitemapGenerator
{
    internal static string Build(string baseUrl, IReadOnlyList<string> tenantSlugs, IReadOnlyList<string> practitionerSlugs)
    {
        baseUrl = baseUrl.TrimEnd('/');
        var sb = new StringBuilder();
        var settings = new XmlWriterSettings { Indent = true, Encoding = Encoding.UTF8 };

        // #3658 — found by reading the served document, not the code: `XmlWriter.Create(StringBuilder)`
        // IGNORES `settings.Encoding` and declares `utf-16`, because a StringBuilder is UTF-16 in memory.
        // The response is written as UTF-8 with a UTF-8 content type, so the document was declaring one
        // encoding and arriving in another — the kind of mismatch a strict sitemap parser is entitled to
        // reject, on the one file whose entire job is to be read by strict parsers.
        //
        // Writing through a StringWriter that reports UTF-8 makes the declaration match the bytes.
        using var buffer = new Utf8StringWriter(sb);
        using var writer = XmlWriter.Create(buffer, settings);
        writer.WriteStartDocument();
        writer.WriteStartElement("urlset", "http://www.sitemaps.org/schemas/sitemap/0.9");

        WriteUrl(writer, baseUrl.TrimEnd('/') + "/", "weekly", "1.0");

        foreach (var slug in tenantSlugs)
            WriteUrl(writer, $"{baseUrl}/s/{slug}/classes", "daily", "0.8");

        foreach (var slug in practitionerSlugs)
            WriteUrl(writer, $"{baseUrl}/p/{slug}", "weekly", "0.7");

        writer.WriteEndElement();
        writer.WriteEndDocument();
        writer.Flush();

        return sb.ToString();
    }

    // The only way to make XmlWriter declare UTF-8 while building into a StringBuilder: the declaration
    // is taken from the underlying writer's Encoding, not from XmlWriterSettings.
    private sealed class Utf8StringWriter : StringWriter
    {
        internal Utf8StringWriter(StringBuilder sb) : base(sb) { }

        public override Encoding Encoding => Encoding.UTF8;
    }

    private static void WriteUrl(XmlWriter w, string loc, string changefreq, string priority)
    {
        w.WriteStartElement("url");
        w.WriteElementString("loc", loc);
        w.WriteElementString("changefreq", changefreq);
        w.WriteElementString("priority", priority);
        w.WriteEndElement();
    }
}
