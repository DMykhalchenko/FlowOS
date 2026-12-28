namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Every anonymous, routable page has a decision recorded about whether <c>/sitemap.xml</c> advertises
/// it (#3726) — the sibling of <see cref="StorefrontDiscoveryGraphCoverageTests"/>, one layer out.
/// </summary>
/// <remarks>
/// <para>
/// That guard asks "can a visitor who LANDED here get anywhere?"; this one asks "can a visitor ARRIVE
/// here at all?". They fail apart: at the time this was written, the discovery graph was complete and
/// accepted live while the sitemap advertised three URLs, none of which was the storefront the platform
/// opens on 15.08. A page can be perfectly woven into the graph and still be unreachable from search.
/// </para>
/// <para>
/// It exists for the same structural reason: <b>inclusion in the sitemap is not a property of a page.</b>
/// Nothing about <c>PublicContentPage.razor</c> read in isolation looks unindexed — the fact lives in a
/// different file entirely, in whichever enumerations <c>SitemapEndpoints</c> happens to run. So a
/// per-page review cannot catch an omission, and did not: four public routes were missing from the
/// sitemap for as long as they had existed.
/// </para>
/// <para>
/// Keyed on ROUTE, not on file. <c>LegalDocumentPage.razor</c> already serves two routes, so a
/// file-keyed table cannot say whether a decision was recorded about the second — and a third
/// <c>@page</c> added to any classified file would leave this green with the route unadvertised, which
/// is the exact failure it is written to prevent, reachable without touching a name it lists.
/// </para>
/// <para>
/// What this does NOT check is that each enumeration is correct — that its predicate matches the page's
/// own, and that every advertised URL renders real content. Those need a database and live in
/// <c>SitemapEndpointTests</c>. What this checks is that nobody added an anonymous page without anyone
/// deciding whether search should know about it.
/// </para>
/// </remarks>
public sealed class SitemapCoverageTests
{
    /// Routes the sitemap advertises, each with HOW its URLs are enumerated. The predicate named here
    /// must be the page's own — a sitemap entry whose predicate is broader than the page's recommends an
    /// address that renders "not found", and because a missing slug still answers HTTP 200 (#3719) a
    /// search engine indexes that as a real page rather than dropping it.
    private static readonly Dictionary<string, string> Indexed = new(StringComparer.Ordinal)
    {
        ["/"] = "static, one entry",
        ["/practitioners"] = "static — the catalog",
        ["/privacy"] = "static",
        ["/terms"] = "static",

        // #4160 — the acquirer-required documents naming FlowOS as seller of the subscription.
        ["/offer"] = "static — public offer, LegalDocumentPage's third route",
        ["/refund-policy"] = "static — refund policy, LegalDocumentPage's fourth route",

        // #4151 — the platform's own pricing. Advertised deliberately, unlike its sibling /bring-flowos:
        // this one IS a landing page, it is the destination the landing footer now points at, and an
        // acquirer reviewing the site is expected to find it.
        ["/pricing"] = "static — the platform's own subscription pricing",

        // #12823 — the terms of the partner role: a public page linked from the landing footer.
        ["/partners"] = "static — the partner role's terms",

        // #4161 — the seller-requisites page the acquirer review expects at its own address, the same
        // requisites /pricing's disclosure block already renders.
        ["/contacts"] = "static — seller legal entity, registration, address, email, phone, support hours",
        // #9893 — the help centre (D52-H3): the list is static, each article is one entry from IHelpCatalogue.All (a slug the page renders is a slug the catalogue holds).
        // #9976 — the class catalogue: enumerated from IClassCatalogueResolver.ResolveAllAsync, and only the pages that are Indexable (a Thin page answers but is in no sitemap; none exists while the flag is off).
        ["/classes"] = "catalogue — the index, advertised when any page is Indexable",
        ["/classes/{City}"] = "catalogue — one entry per Indexable city page",
        ["/classes/{City}/{Group}"] = "catalogue — one entry per Indexable group page, and /classes/online/{group}",
        ["/classes/{City}/{Group}/{District}"] = "catalogue — one entry per Indexable district page of a group (#10317)",
        ["/help"] = "static — the help centre's list",
        ["/guides"] = "the guides' list, advertised while IGuideCatalogue holds a published guide (#10319)",
        ["/guides/{Slug}"] = "one per published guide in IGuideCatalogue.All (the page's own lookup is IGuideCatalogue.Find; a draft has no page)",
        ["/help/{Slug}"] = "one per article in IHelpCatalogue.All (the page's own lookup is IHelpCatalogue.Find)",
        ["/s/{Slug}"] = "one per LISTABLE studio — the catalog's own predicate, shared in code via IPublicStudioDirectoryClient.GetAllListableStudiosAsync",
        ["/s/{Slug}/classes"] = "one per listable studio, same predicate",
        // #4765 — the public storefront, same listable-studio predicate as classes.
        ["/s/{Slug}/shop"] = "one per listable studio, same predicate",
        ["/pages/{TenantSlug}/{Slug}"] = "one per Published ContentPage whose tenant is listable (IContentPageRepository.ListPublishedPagesAsync)",
        ["/p/{Slug}"] = "one per PUBLIC profile (IPractitionerProfileRepository.ListPublicProfilesAsync — Draft/Suspended/Deleted are hidden by the page, so they are not advertised)",
        ["/p/{ActorSlug}/pages/{PageSlug}"] = "one per Published PlatformContentPage whose author has a public profile",
    };

    /// Anonymous routes deliberately NOT advertised, each with the reason.
    private static readonly Dictionary<string, string> Excluded = new(StringComparer.Ordinal)
    {
        // Not "it is unimportant" — the page is live and anonymous. The reason is that whether it belongs
        // on the public surface at all is an OPEN question (#3727: nothing reads what its form collects,
        // `ConversionLeadCaptured` having no subscriber). Advertising a page whose public status is under
        // review would settle that question by accident, in the direction that is harder to undo — a URL
        // in a search index outlives the decision that put it there. If #3727 resolves by keeping the
        // page public with a read path, move this entry to Indexed.
        // #7528 — the page behind an invitation link. The token is a credential sent to one person, and a
        // search result for it would expose an invitation; every state of it is meant to be reached only by link.
        ["/invite/{Token}"] = "a personal invitation link, reachable only by the person it was sent to",
        // #12147 layer 3 — a request form behind the space's and the teacher's own pages (both indexed), shared by link and QR.
        ["/шукаю"] = "a request form, dark behind Release.Relationships.Seek; the public page of demand is «Попит» (D52-X63p)",
        ["/шукають-викладачів"] = "open requests of spaces, dark behind Release.Relationships.SeekTeacher and noindex while empty (#12156)",
        ["/шукають-зал"] = "open hall requests of teachers without names, dark behind Release.Leasing.SeekHall and noindex while empty (#12320)",
        ["/попит"] = "advertised by SitemapEndpoints only while the flag is on and some city has a group of demand",
        ["/попит/{City}"] = "advertised per city that has a group now; a city without one answers noindex",
        ["/s/{Slug}/шукаю"] = "a request form published by link and QR; its space page is the indexed one",
        ["/p/{Slug}/шукаю"] = "a request form published by link and QR; its teacher page is the indexed one",

        ["/bring-flowos"] = "public status unresolved pending #3727; not advertised until it is",

        // #7250, ADR-0024 — the booking widget's framed page. It is not a destination: it exists to be shown
        // inside a studio's own site, is noindex in every environment, and its content is the same schedule
        // /s/{slug}/classes already advertises. A search result landing on a bare sheet would be a dead end.
        ["/embed/s/{Slug}"] = "the booking widget's framed page (ADR-0024): shown inside a studio's site, never a search destination",

        // #4153/#4171 — same reasoning as /bring-flowos above: FeedbackSubmissionCaptured has zero
        // IOutboxEventHandler subscribers today (tracked as #4171, a deliberate, stated scope cut — not
        // an oversight). The page is reachable from the footer regardless; only proactive search-engine
        // advertising is withheld until a read path exists. Move to Indexed once #4171 ships.
        ["/feedback"] = "notification consumer for FeedbackSubmissionCaptured not yet wired (#4171); not advertised until it is",

        // #3855 — anonymous because Meta calls it and because the person it serves may hold no FlowOS
        // credential to sign in with, which is the opposite of wanting it in a search index: it is reached
        // from the confirmation code Meta hands back, or from /privacy. Indexing it would put a page that
        // answers "your deletion request" in front of people who never made one, and its useful state
        // needs a ?code nobody can search for.
        ["/data-deletion"] = "compliance callback surface — reached by confirmation code or from /privacy, never by search",

        // Anonymous because they must be reachable without a session, which is not the same as wanting
        // them in an index: they carry no content, and a credential flow is not a landing page.
        ["/account/sign-in"] = "authentication surface — no content to index",
        ["/account/register"] = "authentication surface — no content to index",
        ["/account/forgot-password"] = "authentication surface — no content to index",
        ["/account/reset-password"] = "authentication surface, reached only by an emailed token",
        ["/account/verify-email"] = "authentication surface, reached only by an emailed token",
        ["/account/phone-claim"] = "authentication surface, reached only by the link of an emailed single-use token (DEC-365)",
        ["/account/complete-facebook-signup-form"] = "authentication surface, reached only mid-signup",
        // #5304 — the Telegram door's waiting step. Anonymous because the person is mid-sign-in and has
        // no session yet, and useless without the `?code=` its own door minted: indexed, it would be a
        // page that can only ever say "this link is no longer usable".
        ["/account/telegram-signin/waiting"] = "authentication surface, meaningless without the code its door mints",
        // #4821 — the post-OAuth phone interstitial, same shape as the Facebook email interstitial above:
        // reachable only mid-signup, from a redirect a search engine will never issue.
        ["/account/complete-phone-signup-form"] = "authentication surface, reached only mid-signup",

        // #8449 — DiscoverPage.razor is [AllowAnonymous] only so the redirect reaches /practitioners for any session.
        ["/discover"] = "redirect shim to /practitioners — answers 302, not 200; the catalogue is advertised under its own address",

        // Advertising an error page is the soft-404 problem inverted: it asks a crawler to index, as
        // content, a page whose entire purpose is to report that there is none.
        ["/error/403"] = "error page — never a destination",
        ["/error/404"] = "error page — never a destination",
        ["/error/500"] = "error page — never a destination",

        // #3794 — BookingPage.razor moved from [Authorize] to [AllowAnonymous] so an anonymous visitor
        // could be told WHY a slot refuses (already started, doesn't exist) before the sign-in wall,
        // instead of the auth challenge eating every reason. That makes it visible to this sweep for the
        // first time, but it was never meant to be indexed: it is the conversion point (page-canon §137),
        // not a landing page a search result should send someone to, and `robots.txt` already disallows
        // `/s/*/book/` independently of this table.
        ["/s/{Slug}/book/{SlotId:guid}"] = "conversion point, not a landing page — robots.txt already disallows /s/*/book/",
        ["/p/{Slug}/buy/{PlanId:guid}"] = "conversion point for a gift of a teacher's plan (#12603); robots.txt disallows /p/*/buy/",
        ["/s/{Slug}/buy/{PlanId:guid}"] = "conversion point, not a landing page — its content (plan name, terms, price) is already advertised inside /s/{slug}'s Абонементи region; robots.txt disallows /s/*/buy/ (page-canon §6)",

        // #6523 Part 3 — the venue-less counterpart of /s/{Slug}/book/{SlotId} above, same reasoning: a
        // conversion point reached only via a link the event's own owning practitioner shares directly,
        // never a landing page a search result should send anyone to. robots.txt disallows /events/*/book/.
        // #9046 layer 3 — a guest's personal booking link. A bearer secret that cancels the booking: never advertised, noindex,
        // robots.txt disallows /b/.
        ["/b/{Token}"] = "a personal bearer link, not a landing page — noindex, robots.txt disallows /b/",
        ["/events/{SlotId:guid}/book"] = "conversion point, not a landing page — robots.txt disallows /events/*/book/",
        ["/m/{Code}"] = "a bearer link into one shared membership (#13667), not a landing page; noindex, robots.txt disallows /m/",
        ["/gift/{Code}"] = "a gift's bearer link, not a landing page — it activates the gift; noindex, robots.txt disallows /gift/",
    };

    [Fact]
    public void EveryAnonymousRoute_HasASitemapDecisionRecorded()
    {
        var unclassified = PublicPageSweep.AnonymousRoutes(PublicPageSweep.PagesRoot)
            .Where(page => !Indexed.ContainsKey(page.Route) && !Excluded.ContainsKey(page.Route))
            .Select(page => $"{page.Route} ({page.File})")
            .ToArray();

        Assert.True(
            unclassified.Length == 0,
            "An anonymous route exists with no decision recorded about whether /sitemap.xml advertises it "
            + "(#3726). A public page absent from the sitemap is not findable by search, and nothing about "
            + "the page itself shows that — the fact lives in SitemapEndpoints.\n"
            + "Add each route below either to Indexed (naming how its URLs are enumerated, and adding the "
            + "enumeration to SitemapEndpoints.HandleAsync plus a case in SitemapEndpointTests) or to "
            + "Excluded (with the reason it is deliberately not advertised).\n"
            + $"Unclassified: {string.Join(", ", unclassified)}.");
    }

    /// <summary>
    /// The control. The guard above passes when it inspects nothing at all — a moved directory, a renamed
    /// attribute, a regex that stopped matching — and an empty sweep is indistinguishable from a fully
    /// classified one. This asserts the instrument still sees the surface it polices, and that both
    /// tables describe routes that exist.
    /// </summary>
    [Fact]
    public void Guard_SeesThePublicSurfaceItPolices()
    {
        var routes = PublicPageSweep.AnonymousRoutes(PublicPageSweep.PagesRoot)
            .Select(page => page.Route)
            .ToArray();

        // One from each folder the sweep must reach. `/` matters most: it is advertised at priority 1.0
        // and lives OUTSIDE Pages/Public, so a sweep scoped to the storefront folder — the obvious scope,
        // and this guard's first one — would have covered neither it nor any /account or /error route,
        // while its own control passed.
        Assert.Contains("/", routes);
        Assert.Contains("/s/{Slug}", routes);
        Assert.Contains("/account/sign-in", routes);
        Assert.Contains("/error/404", routes);

        // Both halves must be populated BY THE SWEEP, not by the tables: an entry naming a route that no
        // longer exists is a decision nobody can violate, and it would quietly shrink what this covers
        // while staying green.
        var stale = Indexed.Keys.Concat(Excluded.Keys)
            .Where(route => !routes.Contains(route))
            .OrderBy(route => route, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            stale.Length == 0,
            $"Named in the sitemap-coverage tables but not found on the public surface: {string.Join(", ", stale)}. "
            + "Delete the entry, or fix the sweep.");
    }
}
