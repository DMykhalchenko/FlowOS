// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Platform;
using System.Text;
using System.Xml;

namespace FlowOS.Web.SEO;

internal static class SitemapEndpoints
{
    internal static IEndpointRouteBuilder MapSitemapEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // Cached because this is an anonymous URL that robots.txt actively points crawlers at, and every
        // hit runs four unpaged cross-tenant reads. The content changes when a studio publishes a page or
        // opens a class — hours apart at best — so a short window costs nothing in freshness and takes the
        // endpoint off the "one crawler, N queries" path entirely.
        endpoints.MapGet("/sitemap.xml", HandleAsync).AllowAnonymous().CacheOutput("sitemap");
        return endpoints;
    }

    /// <summary>
    /// Builds the advertised public surface (#3726).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The rule this method exists to keep: <b>every URL listed here must render real content.</b> A
    /// sitemap is a recommendation to a search engine, and a recommended address that answers with a
    /// "not found" body is a soft-404 — worse than an omission, because the crawler indexes it as a real
    /// page. That is not hypothetical here: a missing slug on the public surface still answers HTTP 200
    /// (#3719), so an over-broad sitemap and that defect compound into "we hand search engines empty
    /// pages", each half looking like cosmetics on its own.
    /// </para>
    /// <para>
    /// So each enumeration below carries the SAME predicate as the page it advertises: a studio must be
    /// listable by the catalog's rule, a content page must be Published, a practitioner profile must be
    /// Active. Before #3726 none of the three held — the sitemap listed every Active tenant, no content
    /// pages at all, and every practitioner profile regardless of status, including Draft, Suspended and
    /// Deleted ones that <c>/p/{slug}</c> itself hides.
    /// </para>
    /// </remarks>
    private static async Task HandleAsync(
        HttpRequest request,
        IPublicStudioDirectoryClient studios,
        IContentPageRepository tenantPages,
        IPlatformContentPageRepository actorPages,
        IPractitionerProfileRepository practitioners,
        IConfiguration configuration,
        CancellationToken ct)
    {
        var baseUrl = ResolveBaseUrl(request, configuration);

        // Each of the four reads applies its own module's public-visibility rule, and none of them
        // restates one here. That is the whole design: a predicate copied into this file is a predicate
        // that will not be updated when the page's own changes.
        var studioSlugByTenantId = (await studios.GetAllListableStudiosAsync(ct))
            .ToDictionary(studio => studio.TenantId, studio => studio.Slug);

        var publicPractitioners = await practitioners.ListPublicProfilesAsync(ct);
        var practitionerSlugByActorId = publicPractitioners.ToDictionary(p => p.ActorId, p => p.Slug);

        var publishedTenantPages = await tenantPages.ListPublishedPagesAsync(ct);
        var publishedActorPages = await actorPages.ListPublishedPagesAsync(ct);

        var entries = new List<SitemapEntry>
        {
            new("/", "weekly", "1.0"),

            // The catalog — the one entry point to everything below, and the page whose own spec defers
            // its sitemap entry to the SEO sweep (#3606). This closes that deferral.
            new("/practitioners", "daily", "0.9"),

            // #4151 — the platform's own pricing. Changes when the plan catalogue does, which is
            // rarely but not never, so it sits between the catalog and the legal documents.
            new("/pricing", "monthly", "0.7"),

            new("/privacy", "yearly", "0.1"),
            new("/terms", "yearly", "0.1"),

            // #4160 — the acquirer-required public offer + refund policy, naming FlowOS as seller.
            new("/offer", "yearly", "0.1"),
            new("/refund-policy", "yearly", "0.1"),

            // #4161 — the seller-requisites page the acquirer review expects at its own address.
            new("/contacts", "yearly", "0.1"),
        };

        foreach (var slug in studioSlugByTenantId.Values)
        {
            // The storefront front door FIRST, and at a higher priority than the schedule. Before #3726
            // the sitemap pointed search at /s/{slug}/classes and never at /s/{slug} — so the address we
            // advertised for a studio was its class list, which on 15.08 opens without booking and may be
            // empty, rather than the page that says who the studio is.
            entries.Add(new($"/s/{slug}", "weekly", "0.8"));
            entries.Add(new($"/s/{slug}/classes", "daily", "0.7"));
            // #4765 — the public storefront: same listable-studio predicate as classes, lower priority
            // (weekly, not daily) since a product catalogue changes far less often than a class schedule.
            entries.Add(new($"/s/{slug}/shop", "weekly", "0.6"));
        }

        foreach (var page in publishedTenantPages)
        {
            // A page whose studio the catalog withholds must not reach search through this door instead —
            // and because the dictionary IS the listable set, that is one lookup rather than a second
            // predicate.
            if (studioSlugByTenantId.TryGetValue(page.TenantId, out var tenantSlug))
                entries.Add(new($"/pages/{tenantSlug}/{page.Slug}", "monthly", "0.6"));
        }

        foreach (var practitioner in publicPractitioners)
            entries.Add(new($"/p/{practitioner.Slug}", "weekly", "0.7"));

        foreach (var page in publishedActorPages)
        {
            // An actor page's URL needs the author's slug, which lives in the Practitioner module. An
            // actor with no public profile has no address to advertise — skipping is the correct outcome,
            // not a guessed segment.
            if (practitionerSlugByActorId.TryGetValue(page.ActorId, out var actorSlug))
                entries.Add(new($"/p/{actorSlug}/pages/{page.Slug}", "monthly", "0.6"));
        }

        // Sorted once, at the point the list is finished. Crawlers do not care about order, but a stable
        // document makes a diff between two fetches readable — and sorting each enumeration separately
        // would have sorted content pages by PAGE slug while the URL leads with the TENANT slug, which
        // looks ordered and is not.
        var xml = SitemapGenerator.Build(
            baseUrl,
            entries.OrderBy(entry => entry.Path, StringComparer.Ordinal).ToList());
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
    internal static string Build(string baseUrl, IReadOnlyList<SitemapEntry> entries)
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

        foreach (var entry in entries)
            WriteUrl(writer, baseUrl + entry.Path, entry.ChangeFrequency, entry.Priority);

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
