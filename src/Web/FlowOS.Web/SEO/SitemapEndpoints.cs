// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Platform;
using System.Text;
using FlowOS.Web.Localization;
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

    private static async Task HandleAsync(HttpRequest request, IConfiguration configuration, CancellationToken ct)
    {
        var entries = await CollectAsync(request.HttpContext.RequestServices, ct);

        var xml = SitemapGenerator.Build(ResolveBaseUrl(request, configuration), entries);
        request.HttpContext.Response.ContentType = "application/xml; charset=utf-8";
        await request.HttpContext.Response.WriteAsync(xml, ct);
    }

    /// <summary>
    /// Builds the advertised public surface (#3726), sorted by path. The one list behind <c>/sitemap.xml</c> and the IndexNow sweep (#13859), so nothing can be announced that the sitemap leaves out. Needs a scope, not a request.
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
    internal static async Task<IReadOnlyList<SitemapEntry>> CollectAsync(IServiceProvider services, CancellationToken ct)
    {
        var studios = services.GetRequiredService<IPublicStudioDirectoryClient>();
        var tenantPages = services.GetRequiredService<IContentPageRepository>();
        var actorPages = services.GetRequiredService<IPlatformContentPageRepository>();
        var practitioners = services.GetRequiredService<IPractitionerProfileRepository>();
        var legalDocuments = services.GetRequiredService<ILegalDocumentRepository>();
        var help = services.GetRequiredService<FlowOS.Web.Help.IHelpCatalogue>();
        var guides = services.GetRequiredService<FlowOS.Web.Guides.IGuideCatalogue>();
        var classCatalogue = services.GetRequiredService<FlowOS.Web.ClassCatalogue.IClassCatalogueResolver>();
        var classActivity = services.GetRequiredService<IPublicClassActivity>();
        var releaseFlags = services.GetRequiredService<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();
        var demand = services.GetRequiredService<FlowOS.Web.Relationships.IPublicDemandClient>();
        var cities = services.GetRequiredService<FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference>();
        var disciplines = services.GetRequiredService<FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader>();

        // Each of the four reads applies its own module's public-visibility rule, and none of them
        // restates one here. That is the whole design: a predicate copied into this file is a predicate
        // that will not be updated when the page's own changes.
        var studioSlugByTenantId = (await studios.GetAllListableStudiosAsync(ct))
            .ToDictionary(studio => studio.TenantId, studio => studio.Slug);

        var publicPractitioners = await practitioners.ListPublicProfilesAsync(ct);
        var practitionerSlugByActorId = publicPractitioners.ToDictionary(p => p.ActorId, p => p.Slug);

        // #10314 — a /p or /s page that answers but is thin (no class in the window, or a profile with no bio) says «noindex, follow» and is not advertised. Same rule as the page's own head
        // (PublicSurfaceExistenceMiddleware); the bios come in one read of the profiles already listed.
        var activity = await classActivity.GetAsync(ct);
        var bioByActorId = (await practitioners.GetByActorIdsAsync([.. publicPractitioners.Select(p => p.ActorId)], ct))
            .ToDictionary(p => p.ActorId, p => p.Bio?.Text);

        var publishedTenantPages = await tenantPages.ListPublishedPagesAsync(ct);
        var publishedActorPages = await actorPages.ListPublishedPagesAsync(ct);

        // Which static routes appear here is SitemapPolicy's decision, not this method's — the guard
        // test compares that list against the real routing table, so a new public page cannot ship
        // without either being listed or having its exclusion written down (#5635). Before that,
        // /bring-flowos, /feedback and /data-deletion had all been answering 200 while absent, and
        // nothing distinguished that from a choice.
        //
        // lastmod is attached only where the content carries a real modification time. For the legal
        // documents that is the published edition's effective date — the one static page set whose
        // copy lives in the database rather than in the binary, and therefore the only one that can
        // answer the question honestly. See SitemapEntry for why a generated timestamp is worse than
        // no timestamp at all.
        var legalLastModified = new Dictionary<string, DateTimeOffset?>(StringComparer.Ordinal);
        foreach (var (route, kind) in LegalRoutes)
        {
            var edition = await legalDocuments.FindPublishedEditionAsync(kind, ct);
            legalLastModified[route] = edition?.EffectiveFrom;
        }

        var entries = SitemapPolicy.AdvertisedStaticRoutes
            .Select(route => new SitemapEntry(
                route,
                legalLastModified.TryGetValue(route, out var lastModified) ? lastModified : null))
            .ToList();

        // #9893 — the help centre is public and written to be found by the question a person types: the list is a static route, each article is one entry,
        // and the article's own `updated` date is a real modification time (it moves with every edit of the text, spec.md → The source of an article).
        foreach (var article in help.All)
            entries.Add(new($"/help/{article.Slug}", new DateTimeOffset(article.Updated.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)));

        // #10319 — the guides: the list while any is published, and each published guide with its own `updated` date (it moves with every edit of the text). A draft is in neither.
        if (guides.All.Count > 0)
        {
            entries.Add(new("/guides", new DateTimeOffset(guides.All.Max(g => g.Updated).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)));
            foreach (var guide in guides.All)
                entries.Add(new($"/guides/{guide.Slug}", new DateTimeOffset(guide.Updated.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)));
        }

        // #9976 — the class catalogue: only an Indexable page is advertised (a Thin one answers but is in no sitemap), and the list is empty while the release flag is off. The resolver is the one
        // decision about a page, so this list and the page's own answer cannot disagree. No lastmod: a slot carries no modification time, and a generated one would be a guess wearing a timestamp.
        foreach (var page in await classCatalogue.ResolveAllAsync(ct))
        {
            if (!page.InSitemap)
                continue;

            entries.Add(new((page.Target.City, page.Target.Group, page.Target.District) switch
            {
                (null, _, _) => "/classes",
                ({ } city, null, _) => $"/classes/{city}",
                ({ } city, { } group, null) => $"/classes/{city}/{group}",
                ({ } city, { } group, { } district) => $"/classes/{city}/{group}/{district}",
            }, null));
        }

        // #13166 (D51-L11) — a direction with several groups is a page of its own, not one of the listed ones: it is advertised when it is Indexable.
        foreach (var city in (await classCatalogue.ResolveAllAsync(ct)).Where(p => p.Target is { City: not null, Group: null }))
        {
            foreach (var direction in disciplines.GetGroups(FlowOS.BuildingBlocks.Domain.Catalogue.CatalogueKind.Discipline).Where(d => d.Families is { Count: > 0 }))
            {
                var page = await classCatalogue.ResolveAsync(city.Target with { Group = direction.Key }, ct);
                if (page.InSitemap)
                    entries.Add(new(page.CanonicalPath, null));
            }
        }

        // #12147 layer 14 — «Попит»: the list and the city pages that have a group now, and none while the flag is off.
        if (releaseFlags.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeek))
        {
            var places = (await demand.GetAsync(ct)).Select(FlowOS.Web.Relationships.PublicDemandRules.PlaceOf).Distinct(StringComparer.Ordinal).ToList();
            if (places.Count > 0)
                entries.Add(new(FlowOS.Web.Relationships.SeekRoutes.DemandPath, null));

            foreach (var place in places)
            {
                var segment = place == FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference.OnlineSlug ? FlowOS.Web.Relationships.PublicDemandRules.OnlineSegment
                    : cities.TryGetBySlug(place, out var city) ? FlowOS.Web.Relationships.PublicDemandRules.SegmentOf(city) : null;
                if (segment is not null)
                    entries.Add(new(FlowOS.Web.Relationships.SeekRoutes.DemandCityPath(segment), null));
            }
        }

        foreach (var (tenantId, slug) in studioSlugByTenantId)
        {
            if (!PublicPageIndexing.IsStudioIndexable(activity.HasTenant(tenantId.Value)))
                continue;

            // The storefront front door FIRST. Before #3726 the sitemap pointed search at
            // /s/{slug}/classes and never at /s/{slug} — so the address we advertised for a studio was its
            // class list, which on 15.08 opens without booking and may be empty, rather than the page that
            // says who the studio is. (That entry used to carry a higher `priority` than the schedule; the
            // field is gone as of #5635 — see SitemapEntry — so ORDER is all that is left to say it with,
            // and order is not a signal a crawler reads. Nothing is lost that was doing anything.)
            //
            // No lastmod for the three storefront URLs: a tenant carries no surfaced content-modification
            // time, and the pages are composed from a schedule and a catalogue that move independently of
            // each other. Inventing one from the newest of them would be a guess wearing a timestamp.
            // #10395 follow-up — the schedule page's lastmod is the newest BookingOpenedAtUtc among the space's public classes: a stored fact («the schedule last gained a class»), not a generated stamp. A cancel
            // or an edit does not move it, so it can lag but never claims a change that did not happen; no class carries the fact → no element.
            var scheduleLastModified = activity.LastOpened(tenantId.Value);
            entries.Add(new($"/s/{slug}", null));
            entries.Add(new($"/s/{slug}/classes", scheduleLastModified));
            // #4765 — the public storefront: same listable-studio predicate as classes.
            entries.Add(new($"/s/{slug}/shop", null));
        }

        foreach (var page in publishedTenantPages)
        {
            // A page whose studio the catalog withholds must not reach search through this door instead —
            // and because the dictionary IS the listable set, that is one lookup rather than a second
            // predicate.
            if (studioSlugByTenantId.TryGetValue(page.TenantId, out var tenantSlug))
                entries.Add(new($"/pages/{tenantSlug}/{page.Slug}", page.UpdatedAt));
        }

        // #6937 — a slug shaped like a phone number is never advertised, whatever the profile's status.
        foreach (var practitioner in publicPractitioners.Where(p => !PractitionerSlug.LooksLikePhone(p.Slug)
                     && PublicPageIndexing.IsPractitionerIndexable(bioByActorId.GetValueOrDefault(p.ActorId), activity.HasActor(p.ActorId.Value))))
            // PractitionerProfile persists CreatedAtUtc and no modification time, so there is nothing
            // honest to emit here. Giving it the creation date would say "this page has not changed since
            // it was made", which is false for every profile anyone has edited. Surfacing a real
            // UpdatedAt is a domain change and belongs to whoever needs it, not to a sitemap task.
            entries.Add(new($"/p/{practitioner.Slug}", null));

        foreach (var page in publishedActorPages)
        {
            // An actor page's URL needs the author's slug, which lives in the Practitioner module. An
            // actor with no public profile has no address to advertise — skipping is the correct outcome,
            // not a guessed segment.
            if (practitionerSlugByActorId.TryGetValue(page.ActorId, out var actorSlug))
                entries.Add(new($"/p/{actorSlug}/pages/{page.Slug}", page.UpdatedAt));
        }

        // Sorted once, at the point the list is finished. Crawlers do not care about order, but a stable
        // document makes a diff between two fetches readable — and sorting each enumeration separately
        // would have sorted content pages by PAGE slug while the URL leads with the TENANT slug, which
        // looks ordered and is not.
        return [.. entries.OrderBy(entry => entry.Path, StringComparer.Ordinal)];
    }

    /// <summary>
    /// The four legal routes and the document kind each renders, so the sitemap can date them from the
    /// published edition rather than leave the one datable static page set undated.
    /// </summary>
    /// <remarks>
    /// One component serves all four (<c>LegalDocumentPage.razor</c>), the route choosing the document —
    /// so the mapping exists there too. It is repeated here rather than shared because the page maps a
    /// route to a KIND to render it, and this maps a route to a kind to date it; a shared table would
    /// couple an SEO concern to a rendering one for four lines. If a fifth document is added, both
    /// change, and the guard test fails on the route until this one does.
    /// </remarks>
    private static readonly (string Route, LegalDocumentKind Kind)[] LegalRoutes =
    [
        ("/privacy", LegalDocumentKind.PrivacyPolicy),
        ("/terms", LegalDocumentKind.TermsOfService),
        ("/offer", LegalDocumentKind.PublicOffer),
        ("/refund-policy", LegalDocumentKind.RefundPolicy),
    ];

    internal static string ResolveBaseUrl(HttpRequest request, IConfiguration configuration) =>
        FlowOS.Web.Presentation.PublicOrigin.Resolve(configuration, request);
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
        // DEC-412 item 5: the same alternates a page's own <head> carries, from the same builder (PublicLanguage.Alternates), so the two cannot disagree.
        writer.WriteAttributeString("xmlns", "xhtml", null, XhtmlNamespace);

        foreach (var entry in entries)
        {
            var alternates = PublicLanguage.Alternates(baseUrl, entry.Path);
            WriteUrl(writer, baseUrl + entry.Path, entry.LastModified, alternates);

            // A page with an English version is two addresses, each listing both: the English one is a URL of its own.
            if (alternates.Count > 0)
                WriteUrl(writer, baseUrl + PublicLanguage.PathIn(entry.Path, PublicLanguage.English), entry.LastModified, alternates);
        }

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

    // W3C Datetime, which is what the sitemap protocol specifies — "yyyy-MM-dd" is legal and is what a
    // date-only change deserves, but the aggregates carry a real instant, so the full form is emitted and
    // the crawler is told exactly what we know. A null lastmod writes no element at all rather than an
    // empty one: an empty <lastmod> is a parse error on the one document whose job is to be parsed.
    private const string XhtmlNamespace = "http://www.w3.org/1999/xhtml";

    private static void WriteUrl(XmlWriter w, string loc, DateTimeOffset? lastModified, IReadOnlyList<(string Hreflang, string Url)> alternates)
    {
        w.WriteStartElement("url");
        w.WriteElementString("loc", loc);
        if (lastModified is { } modified)
            w.WriteElementString("lastmod", modified.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture));
        foreach (var (hreflang, url) in alternates)
        {
            w.WriteStartElement("link", XhtmlNamespace);
            w.WriteAttributeString("rel", "alternate");
            w.WriteAttributeString("hreflang", hreflang);
            w.WriteAttributeString("href", url);
            w.WriteEndElement();
        }

        w.WriteEndElement();
    }
}
