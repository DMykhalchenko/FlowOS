// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.SEO;

/// <summary>
/// WHICH public routes belong in <c>/sitemap.xml</c>, and which are left out on purpose (#5635).
/// </summary>
/// <remarks>
/// <para>
/// <b>The rule.</b> Every route that answers <b>200 to an anonymous visitor</b> is listed, unless it
/// appears in <see cref="DeliberatelyExcludedStaticRoutes"/> with a reason. Nothing else is a
/// criterion — not whether the page is "marketing", not whether it looks worth indexing. Those are
/// judgements, and a judgement nobody wrote down is indistinguishable from an oversight, which is
/// exactly how <c>/bring-flowos</c>, <c>/feedback</c> and <c>/data-deletion</c> came to be absent:
/// each one answers 200 today and no rule anywhere said whether it should be advertised.
/// </para>
/// <para>
/// <b>Why the rule is "list it unless excluded" rather than "list what deserves it".</b> The failure
/// this file exists to prevent is a page shipping with no sitemap decision at all. Under an
/// opt-in rule that failure is silent — the new page simply isn't there, and nothing distinguishes
/// it from a page someone chose to leave out. Under an opt-out rule the same failure is loud:
/// <c>SitemapCoverageGuardTests</c> fails the build and names the route, and the author either lists
/// it or writes down why not. The rule is chosen for which way it fails, not for which list is
/// shorter.
/// </para>
/// <para>
/// <b>Parameterised routes are covered by enumeration, not by this list.</b>
/// <c>/s/{slug}</c>, <c>/p/{slug}</c>, <c>/pages/{tenant}/{slug}</c> and their siblings are emitted
/// one URL per real, publicly-visible entity, each carrying the same visibility predicate as the page
/// it advertises (see <c>SitemapEndpoints</c>). The two conversion points are the exception and are
/// listed below, because a slot id and a plan id are not addresses a stranger can arrive at.
/// </para>
/// </remarks>
internal static class SitemapPolicy
{
    /// <summary>
    /// Anonymous routes deliberately kept out of the sitemap, each with the reason it is out.
    /// </summary>
    /// <remarks>
    /// A route in this dictionary is a DECISION. Deleting a page must delete its row here too —
    /// a reason for a route that no longer exists reads as a rule and is not one.
    /// </remarks>
    internal static readonly IReadOnlyDictionary<string, string> DeliberatelyExcludedStaticRoutes =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/classes"] =
                "Advertised by SitemapEndpoints, but only while the class catalogue (#9976) has an Indexable page: it answers 404 while the release flag is off and "
                + "noindex while it is Thin, so it cannot be an unconditional entry of this list.",
            ["/guides"] =
                "Advertised by SitemapEndpoints, but only while IGuideCatalogue holds a published guide (#10319): it answers 404 while there is none, so it cannot be an unconditional entry of this list.",
            // #12147 layer 13 — the general form; of «Шукаю» and «Попит», the page meant for search is «Попит» (D52-X63p).
            ["/шукаю"] =
                "A request form, dark behind Release.Relationships.Seek (404 while off): an unconditional entry would advertise an address that does not answer.",
            // #12147 layer 14 — «Попит».
            ["/попит"] =
                "Advertised by SitemapEndpoints, but only while Release.Relationships.Seek is on and some city has a group: it answers 404 while the flag is off and noindex while empty.",
            // #12156 layer 6 — «Простори шукають викладачів».
            ["/шукають-викладачів"] =
                "Dark behind Release.Relationships.SeekTeacher (404 while off) and noindex while it lists nothing: an unconditional entry would advertise an address that may not answer; not advertised until the page has shown content in production.",
            // #12320 layer 8 — «Шукають зал».
            ["/шукають-зал"] =
                "Dark behind Release.Leasing.SeekHall (404 while off) and noindex while it lists nothing: an unconditional entry would advertise an address that may not answer; not advertised until the page has shown content in production.",
            ["/discover"] =
                "Answers 302, not 200 — it is a redirect shim to /practitioners "
                + "(DiscoverPage.razor). Advertising a redirect asks a crawler to index an address "
                + "that is not where the content lives; /practitioners is listed in its own right.",
        };

    /// <summary>
    /// Anonymous route TEMPLATES kept out: reachable without an account, but not addresses a stranger
    /// arrives at — they exist only for a specific slot or plan, and they wall off at the branch that
    /// converts.
    /// </summary>
    /// <remarks>
    /// Both carry <c>[AllowAnonymous]</c>, and that attribute is easy to misread as "anyone can do
    /// this" (it cost #5616's feature inventory a false claim). It is what lets the page reach its own
    /// code and decide — showing an anonymous visitor the class, the price and why a slot refuses —
    /// before redirecting to sign-in at the point of booking or purchase (#3794, page-canon §8).
    /// </remarks>
    internal static readonly IReadOnlyDictionary<string, string> DeliberatelyExcludedRouteTemplates =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/s/{Slug}/book/{SlotId:guid}"] =
                "A conversion point for one slot. The address is ephemeral (the slot passes), and "
                + "confirming needs an account.",
            ["/p/{Slug}/buy/{PlanId:guid}"] =
                "A conversion point for one gift of a teacher's plan; sign-in walled at the order.",
            ["/s/{Slug}/buy/{PlanId:guid}"] =
                "A conversion point for one plan. Same shape as booking: reachable to read, "
                + "sign-in walled at purchase.",
            // #6523 Part 3 — the venue-less counterpart of the booking route above: reachable only via a
            // link the event's own owning practitioner shares directly, never an address a stranger
            // arrives at by browsing. Same shape exactly — ephemeral (the slot passes), sign-in walled
            // at the point of confirming.
            // #11551 (D52-X39c) — a gift's link is the whole credential: whoever holds it may activate it.
            // DEC-451 (#13667) — the link into a shared membership: whoever holds it may join it.
            ["/m/{Code}"] =
                "A personal bearer link into one shared membership. It lets its holder join, so it is never advertised.",
            ["/gift/{Code}"] =
                "A personal bearer link to one gift. It activates the gift, so it is never advertised.",
            // #9046 layer 3 — a guest's personal booking link. A bearer secret that can cancel the booking: it must
            // never be advertised, and the page is noindex.
            ["/b/{Token}"] =
                "A personal bearer link to one booking. It cancels the booking, so it is never advertised.",
            // #12147 layer 3 — the «Шукаю» form of a space and of a teacher.
            ["/s/{Slug}/шукаю"] =
                "A form for one request, published by link and QR (D52-X63). It is a conversion point behind the "
                + "space's or teacher's own page, which the sitemap already advertises; dark behind Release.Relationships.Seek.",
            ["/p/{Slug}/шукаю"] =
                "A form for one request, published by link and QR (D52-X63). It is a conversion point behind the "
                + "space's or teacher's own page, which the sitemap already advertises; dark behind Release.Relationships.Seek.",
            // #12147 layer 14 — a city of «Попит».
            ["/попит/{City}"] =
                "Advertised by SitemapEndpoints per city that has a group now; a city without one answers noindex, so the template is not listed as such.",
            ["/events/{SlotId:guid}/book"] =
                "A conversion point for one venue-less slot. The address is ephemeral (the slot "
                + "passes), and confirming needs an account.",
        };

    /// <summary>
    /// The static routes the sitemap advertises. Kept here rather than inline in the handler so the
    /// guard test can compare it against the real routing table instead of against a copy.
    /// </summary>
    internal static readonly IReadOnlyList<string> AdvertisedStaticRoutes =
    [
        "/",
        "/practitioners",
        "/pricing",
        "/partners",
        "/bring-flowos",
        "/feedback",
        "/contacts",
        "/help",
        "/data-deletion",
        "/privacy",
        "/terms",
        "/offer",
        "/refund-policy",
    ];
}
