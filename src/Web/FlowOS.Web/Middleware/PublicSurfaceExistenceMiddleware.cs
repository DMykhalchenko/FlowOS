// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Help;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Middleware;

// #3719 — the public storefront/profile/content-page surface answered HTTP 200 for a slug that does not
// exist: each page's own not-found query ran correctly and rendered the right body, but the status line
// said otherwise. The first two fixes tried both failed against a live server, not a test:
//   1. Each page set `HttpContext.Response.StatusCode = 404` itself, from inside its own render — status
//      landed, but got rewritten to a 302 → /error/404 → 200 by the status-code-pages redirect branch.
//   2. Excluding these routes from that branch and setting the status BEFORE Blazor's router even ran
//      (in this middleware, calling `_next` normally afterward) — no redirect, but the real response
//      still came back `404` with `Content-Length: 0`. Measured live (curl) on this exact branch: setting
//      a non-2xx status ahead of an InteractiveServer render (App.razor + Program.cs's
//      AddInteractiveServerRenderMode are global) makes ASP.NET Core discard the component's rendered
//      body regardless of WHEN the status was set — a framework behaviour, not a timing bug in either
//      attempt.
// So this is the third, and it is the one Yoda's review asked for directly: resolve "does this slug
// exist" and, if not, write BOTH the status and the body from this one layer — never handing the
// not-found response to Blazor's render pipeline at all. One shared body across all five routes (the
// one-message rule already required this to be indistinguishable by REASON; it is now also
// indistinguishable by SURFACE) instead of five page-specific `sh-not-found`/`NotFound` blocks, because
// those blocks were exactly what the interactive render pipeline would not deliver.
//
// #3719 review (Yoda) — a fifth anonymous public surface, `/p/{ActorSlug}/pages/{PageSlug}`
// (`PlatformContentPublicPage.razor`, page-canon §6's "back-to-author" edge), was missing from the first
// four-route version and measured live on staging still answering 200 for both an unknown page slug AND
// an unknown actor slug — the exact case the issue's own title names ("...for a studio OR PRACTITIONER
// that does not exist"). Added below rather than deferred, for the same reason #3728 gave: this is the
// same "edge written down, never built" shape #3720 already fixed five instances of.
internal sealed class PublicSurfaceExistenceMiddleware
{
    private static readonly Regex DiscoverRoute =
        new(@"^/discover/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // #10319 — /guides (the list) and /guides/{slug}: a guide exists when the embedded catalogue holds it published, and the list when it holds any.
    private static readonly Regex GuideRoute =
        new(@"^/guides(?:/(?<slug>[^/]+))?/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex HelpArticleRoute =
        new(@"^/help/(?<slug>[^/]+)/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // #9976 — the class catalogue: /classes, /classes/{city}, /classes/{city}/{group}, /classes/{city}/{group}/{district} (#10317) (and /classes/online/{group}). Whether a page exists is the resolver's decision, not a lookup.
    private static readonly Regex ClassCatalogueRoute =
        new(@"^/classes(?:/(?<city>[^/]+)(?:/(?<group>[^/]+)(?:/(?<district>[^/]+))?)?)?/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex StudioClassesRoute =
        new(@"^/s/(?<slug>[^/]+)/classes/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex StudioShopRoute =
        new(@"^/s/(?<slug>[^/]+)/shop/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // #12147 layer 3 — the «Шукаю» form of a space and of a teacher (D52-X63). Dark behind its release flag, and otherwise there only where the
    // space's deeper addresses are (Active, not withheld) or the teacher's page is (Active, not hidden everywhere).
    private static readonly Regex StudioSeekRoute =
        new($@"^/s/(?<slug>[^/]+)/{Regex.Escape(FlowOS.Web.Relationships.SeekRoutes.Segment)}/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex GeneralSeekRoute =
        new($@"^/{Regex.Escape(FlowOS.Web.Relationships.SeekRoutes.Segment)}/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // #12147 layer 14 — the public «Попит» and its city pages, behind the same flag.
    private static readonly Regex DemandRoute =
        new($@"^/{Regex.Escape(FlowOS.Web.Relationships.SeekRoutes.DemandSegment)}(/(?<city>[^/]+))?/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // #12156 layer 6 — the public «Простори шукають викладачів», behind its own flag (Release.Relationships.SeekTeacher).
    private static readonly Regex TeacherSeekRoute =
        new($@"^/{Regex.Escape(FlowOS.Web.Relationships.SeekRoutes.TeacherSeekSegment)}/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // #12320 layer 8 — the public «Шукають зал», behind Release.Leasing.SeekHall.
    private static readonly Regex HallDemandRoute =
        new($@"^/{Regex.Escape(FlowOS.Web.Relationships.SeekRoutes.HallDemandSegment)}/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex PractitionerSeekRoute =
        new($@"^/p/(?<slug>[^/]+)/{Regex.Escape(FlowOS.Web.Relationships.SeekRoutes.Segment)}/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex StudioHomeRoute =
        new(@"^/s/(?<slug>[^/]+)/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex PractitionerContentPageRoute =
        new(@"^/p/(?<slug>[^/]+)/pages/(?<page>[^/]+)/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex PractitionerProfileRoute =
        new(@"^/p/(?<slug>[^/]+)/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ContentPageRoute =
        new(@"^/pages/(?<tenant>[^/]+)/(?<slug>[^/]+)/?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // #3898 — a tenant slug that the platform itself corrected. The old address is not a typo a visitor
    // made: it is printed in the studio's Instagram and Facebook bios, so the reference studio's traffic
    // arrives on it. Answering it with this file's 404 would break links we published; a permanent
    // redirect moves them, and search engines with them. Remove an entry once nothing outside the app
    // still points at it.
    private static readonly Dictionary<string, string> RenamedTenantSlugs =
        new(StringComparer.Ordinal) { ["sintez"] = "syntez" };

    // Deliberately wider than the routes ResolveAsync governs: everything tenant-scoped moves, including
    // `/s/{slug}/book/{slotId}` — the payment providers' return URL is persisted with the slug in it
    // (`BookingPage.razor`), so a checkout started before the rename lands a paying student on the old
    // address AFTER it, and that one is answered by Blazor rather than by the 404 below.
    private static readonly Regex TenantScopedRoute =
        new(@"^/(?<prefix>s|pages)/(?<slug>[^/]+)(?<rest>/.*)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly RequestDelegate _next;

    public PublicSurfaceExistenceMiddleware(RequestDelegate next) => _next = next;

    private static bool IsPhoneShapedProfilePath(string path)
    {
        var match = PractitionerContentPageRoute.Match(path);
        if (!match.Success)
            match = PractitionerProfileRoute.Match(path);

        return match.Success && PractitionerSlug.LooksLikePhone(match.Groups["slug"].Value);
    }

    public async Task InvokeAsync(
        HttpContext context,
        ITenantRepository tenants,
        IPractitionerProfileRepository practitioners,
        IPublicContentClient contentPages,
        IPublicPlatformContentClient platformContentPages,
        IHelpCatalogue help,
        FlowOS.Web.Guides.IGuideCatalogue guides,
        FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors hiddenActors,
        FlowOS.Web.ClassCatalogue.IClassCatalogueResolver catalogue,
        FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference cities,
        FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader catalogueReader,
        FlowOS.Modules.Platform.Application.Tenants.IWithheldTenants withheldTenants,
        IStringLocalizer<PublicResource> localizer,
        FlowOS.Web.SEO.IPublicClassActivity classActivity)
    {
        var path = context.Request.Path.Value ?? string.Empty;

        // #9974 — a profile or content page under an address that is a phone number is never indexed: the page carries the meta, and this header says the same to a crawler that never reads the HTML head.
        // Sent before anything else is decided, so it rides on the page, a redirect and a 404 alike.
        if (IsPhoneShapedProfilePath(path))
            context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";

        // #9973 — the catalogue is /practitioners (#8449); this route is kept only for links written before
        // that. Answered here, ahead of Blazor, as a permanent redirect: the component it used to render
        // navigated client-side, which a crawler sees as a 302.
        if (DiscoverRoute.IsMatch(path))
        {
            context.Response.Headers.CacheControl = "public, max-age=86400";
            context.Response.Redirect("/practitioners" + context.Request.QueryString, permanent: true);
            return;
        }

        var moved = await RenamedSlugTargetAsync(path, tenants, context.RequestAborted).ConfigureAwait(false);
        if (moved is not null)
        {
            // A 301 with no freshness is cached by browsers and crawlers indefinitely — it is the one
            // thing here a revert cannot undo. A day keeps the permanence search engines act on while
            // leaving the entry actually retirable, instead of retirable only in a comment.
            context.Response.Headers.CacheControl = "public, max-age=86400";
            context.Response.Redirect(moved + context.Request.QueryString, permanent: true);
            return;
        }

        // #9976 — a catalogue page answers its own state: Absent (or a path that names no page) is a 404 written here, ahead of Blazor, for the reason above; a page whose address is not its canonical
        // one (a capital, a trailing slash) moves permanently to it; and a Thin page says «noindex, follow» in a header as well as in its markup, so a crawler that never reads the head hears it too.
        if (ClassCatalogueRoute.Match(path) is { Success: true } catalogueRoute)
        {
            var target = FlowOS.Web.ClassCatalogue.ClassCatalogueTarget.TryParse(
                catalogueRoute.Groups["city"].Value, catalogueRoute.Groups["group"].Value, catalogueRoute.Groups["district"].Value, cities, catalogueReader);
            var resolution = target is null ? null : await catalogue.ResolveAsync(target, context.RequestAborted).ConfigureAwait(false);
            if (resolution is null || resolution.State == FlowOS.Web.ClassCatalogue.ClassCataloguePageState.Absent)
            {
                await PublicNotFoundResponse.WriteAsync(context, localizer).ConfigureAwait(false);
                return;
            }

            if (!string.Equals(path, resolution.CanonicalPath, StringComparison.Ordinal))
            {
                context.Response.Redirect(resolution.CanonicalPath + context.Request.QueryString, permanent: true);
                return;
            }

            if (resolution.RobotsDirective is { } directive)
                context.Response.Headers["X-Robots-Tag"] = directive;

            await _next(context).ConfigureAwait(false);
            return;
        }

        // #10319 — a draft or an unknown guide, and the list while nothing is published, answer 404 here, ahead of Blazor, like an unknown help article.
        if (GuideRoute.Match(path) is { Success: true } guide)
        {
            var guideExists = guide.Groups["slug"].Success ? guides.Find(guide.Groups["slug"].Value) is not null : guides.All.Count > 0;
            if (!guideExists)
            {
                await PublicNotFoundResponse.WriteAsync(context, localizer).ConfigureAwait(false);
                return;
            }

            await _next(context).ConfigureAwait(false);
            return;
        }

        // The flag is read from the request's services: a test that builds this middleware without one reads it as off.
        var demand = DemandRoute.Match(path);
        if (demand.Success || StudioSeekRoute.IsMatch(path) || PractitionerSeekRoute.IsMatch(path) || GeneralSeekRoute.IsMatch(path))
        {
            var flags = context.RequestServices?.GetService(typeof(FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate))
                as FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate;
            if (flags?.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeek) != true)
            {
                await PublicNotFoundResponse.WriteAsync(context, localizer).ConfigureAwait(false);
                return;
            }
        }

        if (TeacherSeekRoute.IsMatch(path))
        {
            var flags = context.RequestServices?.GetService(typeof(FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate))
                as FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate;
            if (flags?.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.RelationshipsSeekTeacher) != true)
            {
                await PublicNotFoundResponse.WriteAsync(context, localizer).ConfigureAwait(false);
                return;
            }

            // A list with no open request answers its visitor and says «noindex, follow»: there is nothing a search result could show.
            if (context.RequestServices?.GetService(typeof(FlowOS.Web.Relationships.IPublicTeacherSeekClient)) is FlowOS.Web.Relationships.IPublicTeacherSeekClient seekClient
                && (await seekClient.GetAsync(context.RequestAborted).ConfigureAwait(false)).Count == 0)
            {
                context.Response.Headers.TryAdd("X-Robots-Tag", FlowOS.Web.SEO.PublicPageIndexing.ThinDirective);
                context.Items[FlowOS.Web.SEO.PublicPageIndexing.ThinItemKey] = true;
            }
        }

        if (HallDemandRoute.IsMatch(path))
        {
            var flags = context.RequestServices?.GetService(typeof(FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate))
                as FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate;
            if (flags?.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.LeasingSeekHall) != true)
            {
                await PublicNotFoundResponse.WriteAsync(context, localizer).ConfigureAwait(false);
                return;
            }

            // A list with no open request answers its visitor and says «noindex, follow»: there is nothing a search result could show.
            if (context.RequestServices?.GetService(typeof(FlowOS.Web.Leasing.IPublicHallDemandClient)) is FlowOS.Web.Leasing.IPublicHallDemandClient hallDemand
                && (await hallDemand.GetAsync(context.RequestAborted).ConfigureAwait(false)).Count == 0)
            {
                context.Response.Headers.TryAdd("X-Robots-Tag", FlowOS.Web.SEO.PublicPageIndexing.ThinDirective);
                context.Items[FlowOS.Web.SEO.PublicPageIndexing.ThinItemKey] = true;
            }
        }

        // «Попит»: an unknown city is no page; a list or a city with no group answers its visitor and says «noindex, follow».
        if (demand.Success && context.RequestServices?.GetService(typeof(FlowOS.Web.Relationships.IPublicDemandClient)) is FlowOS.Web.Relationships.IPublicDemandClient demandClient
            && context.RequestServices.GetService(typeof(FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference)) is FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference cityReference)
        {
            var segment = demand.Groups["city"];
            var place = segment.Success ? FlowOS.Web.Relationships.PublicDemandRules.PlaceOfSegment(segment.Value, cityReference) : null;
            if (segment.Success && place is null)
            {
                await PublicNotFoundResponse.WriteAsync(context, localizer).ConfigureAwait(false);
                return;
            }

            var groups = await demandClient.GetAsync(context.RequestAborted).ConfigureAwait(false);
            if (!groups.Any(g => place is null || FlowOS.Web.Relationships.PublicDemandRules.PlaceOf(g) == place))
            {
                context.Response.Headers.TryAdd("X-Robots-Tag", FlowOS.Web.SEO.PublicPageIndexing.ThinDirective);
                context.Items[FlowOS.Web.SEO.PublicPageIndexing.ThinItemKey] = true;
            }
        }

        var (exists, subject) = await ResolveAsync(path, tenants, withheldTenants, practitioners, contentPages, platformContentPages, help, hiddenActors, () => ViewerActorAsync(context), context.RequestAborted)
            .ConfigureAwait(false);

        // null = not one of the routes this middleware governs; fall through to Blazor as normal.
        if (exists == false)
        {
            await PublicNotFoundResponse.WriteAsync(context, localizer).ConfigureAwait(false);
            return;
        }

        // #10314 — a page that exists but has nothing a search result could show answers its visitor and says «noindex, follow»: in the header here, and in the head through the request item
        // (App.razor). TryAdd: a stricter value set above (the phone-shaped slug's «noindex, nofollow») stays.
        if (subject is not null && !await IsIndexableAsync(subject, classActivity, context.RequestAborted).ConfigureAwait(false))
        {
            context.Response.Headers.TryAdd("X-Robots-Tag", FlowOS.Web.SEO.PublicPageIndexing.ThinDirective);
            context.Items[FlowOS.Web.SEO.PublicPageIndexing.ThinItemKey] = true;
        }

        await _next(context).ConfigureAwait(false);
    }

    /// <summary>What an index decision about a public page is made of: the space behind <c>/s/{slug}</c>, or the person and bio behind <c>/p/{slug}</c>.</summary>
    internal sealed record IndexSubject(Guid? TenantId, Guid? ActorId, string? Bio);

    internal static async Task<bool> IsIndexableAsync(IndexSubject subject, FlowOS.Web.SEO.IPublicClassActivity classActivity, CancellationToken cancellationToken)
    {
        var activity = await classActivity.GetAsync(cancellationToken).ConfigureAwait(false);
        return subject switch
        {
            { TenantId: { } tenant } => FlowOS.Web.SEO.PublicPageIndexing.IsStudioIndexable(activity.HasTenant(tenant)),
            { ActorId: { } actor } => FlowOS.Web.SEO.PublicPageIndexing.IsPractitionerIndexable(subject.Bio, activity.HasActor(actor)),
            _ => true,
        };
    }

    /// <summary>
    /// The path this request should have asked for, or <c>null</c> when its tenant segment names no
    /// renamed slug — or names one that is still held. The rest of the path is carried through, so a deep
    /// link keeps its destination. Public so the decision can be tested without a live server.
    /// </summary>
    public static async Task<string?> RenamedSlugTargetAsync(
        string path, ITenantRepository tenants, CancellationToken cancellationToken)
    {
        if (TenantScopedRoute.Match(path) is not { Success: true } match)
            return null;

        // Slugs are persisted lower-cased (Tenant.Create / Tenant.ChangeSlug) and FindBySlugAsync
        // compares exactly, so the request's own casing is normalised before BOTH lookups — otherwise
        // `/s/SINTEZ` reads as "no tenant holds this" and redirects away from a tenant that does.
        var slug = match.Groups["slug"].Value.ToLowerInvariant();
        if (!RenamedTenantSlugs.TryGetValue(slug, out var current))
            return null;

        // A permanent redirect is for an address NOBODY holds. While a tenant still answers on the old
        // slug — the rename not yet applied, or another studio having taken the name since — that tenant
        // owns its address: its suspended state, its unpublished pages and its 404s stay its own, instead
        // of being cached forever as "moved to a different studio". This is also why nothing here needs
        // ordering against the database rename in `ReferenceSyntezScenario`.
        if (await tenants.FindBySlugAsync(slug, cancellationToken).ConfigureAwait(false) is not null)
            return null;

        // …and only TO an address that answers. `reference-syntez` is in the `reference` seed profile
        // alone (`SeedProfile`), so on every `demo`/`dev-rich` database — and on any environment where
        // this studio is absent or deactivated — the target holds nothing, and a redirect there would be
        // a permanently cached 301 into a 404: strictly worse than the 404 it replaced. The argument for
        // the gate above is the same one, carried the rest of the way.
        if (await tenants.FindBySlugAsync(current, cancellationToken).ConfigureAwait(false) is null)
            return null;

        // Through PathString, not string concatenation: `Request.Path` is percent-DECODED, and writing a
        // decoded segment into the Location header hands Kestrel a non-ASCII (a Cyrillic page slug) or
        // control character (an encoded CRLF) it refuses — turning what was a 404 into a 500.
        return new PathString($"/{match.Groups["prefix"].Value}/{current}{match.Groups["rest"].Value}")
            .ToUriComponent();
    }


    // D52-P10 — who is looking, read from the sign-in cookie itself because this middleware runs BEFORE authentication. Asked only for a profile that is not Active.
    private static async Task<Guid?> ViewerActorAsync(HttpContext context)
    {
        var result = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme).ConfigureAwait(false);
        var raw = result.Principal?.FindFirst(FlowClaimTypes.PlatformActorId)?.Value;
        return raw is not null && Guid.TryParse(raw, out var actor) ? actor : null;
    }

    private static async Task<(bool? Exists, IndexSubject? Subject)> ResolveAsync(
        string path,
        ITenantRepository tenants,
        FlowOS.Modules.Platform.Application.Tenants.IWithheldTenants withheldTenants,
        IPractitionerProfileRepository practitioners,
        IPublicContentClient contentPages,
        IPublicPlatformContentClient platformContentPages,
        IHelpCatalogue help,
        FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors hiddenActors,
        Func<Task<Guid?>> viewerActor,
        CancellationToken cancellationToken)
    {
        // #9973 — an unknown article slug answered 200 with «Такої статті немає»; the catalogue is in memory.
        if (HelpArticleRoute.Match(path) is { Success: true } article)
            return (help.Find(article.Groups["slug"].Value) is not null, null);

        var studioMatch = StudioClassesRoute.Match(path) is { Success: true } classes ? classes
            : StudioShopRoute.Match(path) is { Success: true } shop ? shop
            : StudioSeekRoute.Match(path) is { Success: true } seek ? seek
            : StudioHomeRoute.Match(path);
        if (studioMatch.Success)
        {
            var tenant = await tenants.FindBySlugAsync(studioMatch.Groups["slug"].Value, cancellationToken)
                .ConfigureAwait(false);
            // D32-K-E3 (DEC-292, #7532) — the HOME of a suspended space answers its visitor (the page says «зараз не приймає записи»), it is not a 404; every deeper address stays one, and a withheld review account stays
            // invisible. No index subject: the page carries its own noindex.
            if (tenant is { Status: TenantStatus.Suspended } && StudioHomeRoute.IsMatch(path))
                return (!await withheldTenants.IsWithheldAsync(tenant.Id, cancellationToken).ConfigureAwait(false), null);

            if (tenant is not { Status: TenantStatus.Active })
                return (false, null);

            // The form is not a page a search result shows: it carries no index subject.
            var studioSubject = StudioSeekRoute.IsMatch(path) ? null : new IndexSubject(tenant.Id.Value, null, null);

            // DEC-401 / #10222 — a review account's studio does not exist for anybody but that account itself: the
            // reviewer signs in and reaches it, an anonymous visitor or a crawler gets the same 404 as for a slug
            // nobody holds. Asked only for a withheld studio, so every other studio pays one indexed read.
            if (!await withheldTenants.IsWithheldAsync(tenant.Id, cancellationToken).ConfigureAwait(false))
                return (true, studioSubject);

            return (await viewerActor().ConfigureAwait(false) is { } viewer
                && await withheldTenants.IsReviewAccountOfAsync(tenant.Id, viewer, cancellationToken).ConfigureAwait(false), studioSubject);
        }

        // Checked BEFORE the bare practitioner-profile route below: an actor's own content page must
        // both name a real, Active profile AND a page that profile actually published — an unknown page
        // slug under a real practitioner is exactly the case measured live still answering 200.
        var practitionerPageMatch = PractitionerContentPageRoute.Match(path);
        if (practitionerPageMatch.Success)
        {
            // #5229 — the route captures `[^/]+`, so this is handed anything without a slash. A value
            // that is not a slug names no profile, which is what this method reports: false, not a throw.
            if (!PractitionerSlug.TryFrom(practitionerPageMatch.Groups["slug"].Value, out var pageOwnerSlug))
                return (false, null);

            var profile = await practitioners.FindBySlugAsync(pageOwnerSlug, cancellationToken)
                .ConfigureAwait(false);
            if (profile is not { Status: PractitionerStatus.Active })
                return (false, null);

            if (await HiddenEverywhereAsync(hiddenActors, profile.ActorId, cancellationToken).ConfigureAwait(false))
                return (false, null);

            var page = await platformContentPages.GetPublishedPageAsync(
                profile.ActorId, practitionerPageMatch.Groups["page"].Value, cancellationToken).ConfigureAwait(false);
            return (page is not null, null);
        }

        if (PractitionerSeekRoute.Match(path) is { Success: true } seekMatch)
        {
            if (!PractitionerSlug.TryFrom(seekMatch.Groups["slug"].Value, out var seekSlug))
                return (false, null);

            var teacher = await practitioners.FindBySlugAsync(seekSlug, cancellationToken).ConfigureAwait(false);
            return (teacher is { Status: PractitionerStatus.Active }
                && !await HiddenEverywhereAsync(hiddenActors, teacher.ActorId, cancellationToken).ConfigureAwait(false), null);
        }

        var practitionerMatch = PractitionerProfileRoute.Match(path);
        if (practitionerMatch.Success)
        {
            if (!PractitionerSlug.TryFrom(practitionerMatch.Groups["slug"].Value, out var profileSlug))
                return (false, null);

            var profile = await practitioners.FindBySlugAsync(profileSlug, cancellationToken)
                .ConfigureAwait(false);

            // #10012, DEC-139 item 4 — a person hidden Everywhere (a locked account) has no page at all, not even for its owner; at Catalogue the direct link answers.
            if (profile is not null && await HiddenEverywhereAsync(hiddenActors, profile.ActorId, cancellationToken).ConfigureAwait(false))
                return (false, null);

            if (profile is { Status: PractitionerStatus.Active })
                return (true, new IndexSubject(null, profile.ActorId.Value, profile.Bio?.Text));

            // D52-P10 — a profile that is not Active has no public page, but its OWNER opens it to see how it will look (and to publish it); anyone else gets the 404.
            return (profile is { Status: PractitionerStatus.Draft or PractitionerStatus.Suspended }
                && await viewerActor().ConfigureAwait(false) is { } viewer
                && viewer == profile.ActorId.Value, null);
        }

        var pageMatch = ContentPageRoute.Match(path);
        if (pageMatch.Success)
        {
            var page = await contentPages.GetPublishedPageBySlugAsync(
                pageMatch.Groups["tenant"].Value, pageMatch.Groups["slug"].Value, cancellationToken).ConfigureAwait(false);
            return (page is not null, null);
        }

        return (null, null);
    }

    // Not seeded reads as hidden (DEC-139 item 8): the opposite failure serves a person the platform meant to take down.
    private static async Task<bool> HiddenEverywhereAsync(
        FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors hiddenActors,
        FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId,
        CancellationToken cancellationToken) =>
        (await hiddenActors.GetAsync(FlowOS.BuildingBlocks.Application.Platform.HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false)).Hides(actorId);
}
