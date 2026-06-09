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

        var practitionerSlugs = await practitioner.PractitionerProfiles
            .Where(p => p.Slug.Value != null && p.Slug.Value != string.Empty)
            .Select(p => p.Slug.Value)
            .ToListAsync(ct);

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

        using var writer = XmlWriter.Create(sb, settings);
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

    private static void WriteUrl(XmlWriter w, string loc, string changefreq, string priority)
    {
        w.WriteStartElement("url");
        w.WriteElementString("loc", loc);
        w.WriteElementString("changefreq", changefreq);
        w.WriteElementString("priority", priority);
        w.WriteEndElement();
    }
}
