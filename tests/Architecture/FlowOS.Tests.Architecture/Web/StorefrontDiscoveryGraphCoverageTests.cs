namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guards page-canon §6 → <i>"The graph is the canon; the individual page specs are not"</i> (#3720):
/// every anonymous storefront page has a decision recorded about where it hands the visitor onward.
/// </summary>
/// <remarks>
/// <para>
/// This guard exists because of HOW the five missing edges of #3720 were missed. Each of the four
/// pages rendered correctly, passed its own review, and had its own spec — and four of the five edges
/// were absent from the specs too. A per-page check cannot catch that, because <b>an edge is not a
/// property of a page</b>: nothing about <c>/pages/{tenant}/{page}</c> read in isolation looks
/// incomplete, and whether it is a dead end depends on a <i>different</i> page's link list.
/// </para>
/// <para>
/// So this guard does the one thing a per-page review structurally cannot: it enumerates the
/// <b>surface</b> — every anonymous page in the funnel, from the filesystem — and requires each one
/// to be classified. It does NOT check that a link is rendered; that is the component suite's job
/// (<c>StorefrontDiscoveryGraphTests</c>, which asserts on rendered link lists). What it checks is
/// that nobody added a storefront page without anyone deciding whether it is a dead end. A new
/// public page fails here until it is named below.
/// </para>
/// <para>
/// The classification is deliberately coarse — <i>has an onward edge</i> vs <i>terminal, and here is
/// why</i>. A finer table would drift from the code and become a second, weaker source of truth
/// alongside the canon.
/// </para>
/// </remarks>
public sealed class StorefrontDiscoveryGraphCoverageTests
{
    /// Storefront pages that carry the visitor onward, with the edge each owes (page-canon §6 table).
    private static readonly Dictionary<string, string> EdgesOwed = new(StringComparer.Ordinal)
    {
        ["PractitionerDirectoryPage.razor"] = "rows → /p/{slug} and /s/{slug}",
        ["StudioPublicHomePage.razor"] = "→ /s/{slug}/classes, /pages/{slug}/{page}, /p/{slug}, /practitioners (back, via the eyebrow, #5690)",
        ["StudioClassesPage.razor"] = "→ /s/{slug} (back), /s/{slug}/book/{id}",
        // #4765 — the shop's product grid has no per-product detail route in this slice (see its spec's
        // *Scope*), so its only onward edge is the same back-to-studio one the class list owes.
        ["StudioShopPage.razor"] = "→ /s/{slug} (back to studio, header + empty-state action)",
        ["PublicContentPage.razor"] = "→ /s/{tenant} (back, via the tenant-name eyebrow)",
        ["PractitionerPublicProfilePage.razor"] = "→ /p/{slug}/pages/{page}, /s/{slug}/book/{id} (Sessions list, #4087), /s/{slug} (Where I teach list, #4087), /practitioners (back, via the eyebrow, #5690)",
        // #9976 — the class catalogue is a landing page for the query «йога у Києві»: its rows go on to the space's booking page, its breadcrumbs back to the catalogue, its cards to the group pages (ClassCataloguePageTests).
        ["ClassCataloguePage.razor"] = "rows → /s/{slug}/book/{id}; breadcrumbs → /practitioners and the city page; cards and chips → /classes/{city}/{group}",
        ["PlatformContentPublicPage.razor"] = "→ /p/{slug} (back-to-author)",
        // #10319 — a guide is a landing page for a local query («йога на Подолі»): its classes block goes on to the space's booking page and the space's classes, its crumbs to /guides, its text to the space and the catalogue (GuidesTests).
        ["GuidePage.razor"] = "classes block → /s/{slug}/book/{id} and /s/{slug}/classes; breadcrumbs → / and /guides; the text → /s/{slug}, /classes/{city}/{group}",
        ["GuidesPage.razor"] = "rows → /guides/{slug}; back → / (GuidesTests)",

        // #3794 — [Authorize] → [AllowAnonymous], so an anonymous visitor can be told WHY a slot refuses
        // before the sign-in wall instead of the wall eating every reason. Every render state (Ready,
        // NotFound, AlreadyStarted, Success, Returned) carries a "back to classes" link — asserted in
        // BookingPageTests (BookingPageTests.cs), which already carries this page's full harness, the
        // same precedent as PractitionerDirectoryPage's front-door edge below.
        ["BookingPage.razor"] = "→ /s/{slug}/classes (back to classes, rendered in every state)",
        // #12147 layer 3 — the «Шукаю» form hands on to the schedule it was opened beside, in the form and on «Запит надіслано» (SeekFormPageTests).
        ["SeekFormPage.razor"] = "→ /s/{slug}/classes (space) or /p/{slug} (teacher), in the form and after sending",
        // #12147 layer 14 — «Попит» hands on to the request form and to «Почати викладати» in every state (PublicDemandWebTests).
        ["SpaceSeekPublicPage.razor"] = "→ /activate (answer or start teaching), /me/notifications (a teacher's own row)",
        ["HallDemandPublicPage.razor"] = "→ /activate (offer a hall or rent one out), /me/feed (an owner's own halls)",
        ["DemandPublicPage.razor"] = "→ /шукаю (leave a request), /activate (start teaching)",
        ["MembershipPurchasePage.razor"] = "→ /s/{slug} (the studio's name, rendered in every state), /s/{slug}/classes (the next move after a settled purchase)",
        // #12603 — a teacher's plan as a gift (TeacherGiftBuyPageTests).
        ["TeacherGiftBuyPage.razor"] = "→ /p/{slug} (back, in every state), /me/messages/c/new (write to the teacher once ordered)",
    };

    /// Anonymous pages that are correctly terminal — each with the reason it owes no onward edge.
    private static readonly Dictionary<string, string> Terminal = new(StringComparer.Ordinal)
    {
        // #9893 (D52-H3) — the help centre is a platform instrument, not a storefront: it belongs to no studio or practitioner, so it owes no storefront edge.
        // Its own graph is the article's «Далі» list and the list column, both asserted in HelpPagesTests.
        ["HelpIndexPage.razor"] = "/help — the platform's help list, owned by no studio or practitioner; its onward edges are the articles themselves",
        ["HelpArticlePage.razor"] = "/help/{slug} — one platform help article, owned by no studio or practitioner; its onward edges are «Далі» and the list column (HelpPagesTests)",

        ["PartnersPage.razor"] = "/partners — the platform's own terms of the partner role (#12823), owned by no studio or practitioner; its onward edges are the repository and the contact address (PartnersPageTests)",
        ["LegalDocumentPage.razor"] = "/privacy — a platform instrument, not a storefront page: it belongs to no studio or practitioner, so there is no 'back' that is anywhere in particular",

        // #3855 — same shape as its sibling above: a platform compliance instrument, owned by no studio or
        // practitioner, so it owes no storefront edge. It is not a landing page in the sense this guard
        // protects — nobody arrives here from Instagram or search (it is excluded from the sitemap for
        // exactly that reason); they arrive holding a confirmation code Meta gave them. It does carry a
        // link to /privacy, but that is a sibling document rather than an onward step in the funnel, so
        // classifying it as an edge would overstate what it is.
        ["DataDeletionPage.razor"] = "/data-deletion — a platform compliance instrument reached by confirmation code, belonging to no studio or practitioner; its /privacy link is a sibling document, not a funnel edge",
        // Terminal because of WHO it addresses — a prospective host, not a visitor browsing the
        // storefront — and NOT because "the submission is the onward movement", which was this entry's
        // first justification and rested on a mechanism that does not exist: `ConversionLeadCaptured`
        // has zero `IOutboxEventHandler` subscribers, so nothing reads what the form collects (#3727,
        // found by this guard surfacing the page as unclassified). Caught in review on #3743. If #3727
        // resolves by taking the page off the public surface, delete this entry; if it resolves by
        // building a read path, the classification stands and this note can lose the caveat.
        ["ConversionFormPage.razor"] = "/bring-flowos — addressed to a prospective HOST, not a storefront visitor: it belongs to no studio or practitioner, so there is no onward edge it owes. See #3727 for the separate question of whether it should be publicly reachable at all",

        // #4151 — same shape as ConversionFormPage above, and terminal for the same reason: it addresses
        // a prospective HOST deciding whether to run their practice here, not a visitor browsing for a
        // class. It sells the PLATFORM's own subscription, so it belongs to no studio or practitioner and
        // there is no storefront edge it could owe. It does carry links — register, /bring-flowos,
        // /terms, /privacy — but those are the funnel it heads and its own legal siblings, not an onward
        // step into somebody's storefront.
        ["PricingPage.razor"] = "/pricing — the platform's own subscription pricing, addressed to a prospective host rather than a storefront visitor: it belongs to no studio or practitioner, so there is no storefront edge it owes",

        // #4161 — same shape as PricingPage and DataDeletionPage above: a platform disclosure
        // instrument, belonging to no studio or practitioner. It carries links to /terms and /privacy,
        // but those are legal siblings, not an onward step into somebody's storefront — it is not a
        // landing page in the sense this guard protects, and owes no funnel edge.
        ["ContactsPage.razor"] = "/contacts — seller requisites disclosure, addressed to an acquirer reviewer rather than a storefront visitor: it belongs to no studio or practitioner, so there is no storefront edge it owes",

        // #4153 — same shape as ContactsPage above: a platform-scoped instrument (a message box, not a
        // studio's storefront), addressed to whoever wants to report a bug or leave a suggestion rather
        // than a visitor browsing a studio's classes. Belongs to no studio or practitioner, so it owes
        // no storefront edge. Its /`` back-to-home link on the done state is a return, not a funnel step.
        ["FeedbackPage.razor"] = "/feedback — a platform-scoped message box, addressed to whoever wants to report a bug or leave a suggestion rather than a storefront visitor: it belongs to no studio or practitioner, so there is no storefront edge it owes",

        // #6523 Part 3 — same shape as DataDeletionPage above: nobody arrives here from Instagram or
        // search (it is EXCLUDED from the sitemap for exactly that reason, SitemapPolicy), they arrive
        // holding a link the event's own owning practitioner shared with them directly. A venue-less
        // slot's InstructorActorId/InstructorProfileSlug are always empty (no StudioInstructorId row can
        // exist with no tenant, #2719) — there is no public practitioner profile this page could even
        // link onward to. It belongs to a practitioner rather than a studio, but the practitioner has no
        // public storefront page of their own linked from here, so there is no onward edge to record.
        ["BookingLinkPage.razor"] = "/b/{token} — a guest's personal booking link (#9046): a secret reached only from the confirmation, the calendar file or a forwarded message; never browsed into, noindex",
        ["VenuelessBookingPage.razor"] = "/events/{id}/book — reached only via a shared link, never browsed into; no public profile to hand the visitor onward to (see comment)",
        // #11551 — the boards GiftRedeem* draw no way into the storefront before the activation; after it «Обрати заняття» leads to the space's classes.
        ["MembershipJoinPage.razor"] = "/m/{code} — a shared membership's bearer link, reached only from the message its owner sent; MembershipJoin draws no way into the storefront",
        ["GiftRedeemPage.razor"] = "/gift/{code} — a gift's bearer link, reached only from a message the buyer sent; never browsed into, noindex",
    };

    [Fact]
    public void EveryAnonymousStorefrontPage_HasADiscoveryGraphDecisionRecorded()
    {
        var unclassified = AnonymousPublicPages()
            .Where(name => !EdgesOwed.ContainsKey(name) && !Terminal.ContainsKey(name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            unclassified.Length == 0,
            "A new anonymous public page exists with no decision recorded about where it hands the visitor "
            + "onward (page-canon §6 → 'The graph is the canon', #3720). Every storefront page is a LANDING "
            + "page — visitors arrive from Instagram, search or /practitioners, never by walking inward — so "
            + "a page with no onward edge is a dead end for whoever landed on it.\n"
            + "Add each page below either to EdgesOwed (with the edge, and a rendered-link assertion in "
            + "StorefrontDiscoveryGraphTests) or to Terminal (with the reason it owes none).\n"
            + $"Unclassified: {string.Join(", ", unclassified)}.");
    }

    /// <summary>
    /// The control. The guard above passes when it inspects nothing at all — a moved directory, a
    /// renamed attribute, a regex that stopped matching — and an empty sweep is indistinguishable from
    /// a fully classified one. This asserts the instrument still sees the funnel, and that both halves
    /// of its classification are actually populated by the sweep rather than by the table.
    /// </summary>
    [Fact]
    public void Guard_SeesTheStorefrontItPolices()
    {
        var pages = AnonymousPublicPages().ToArray();

        Assert.Contains("StudioPublicHomePage.razor", pages);
        Assert.Contains("PublicContentPage.razor", pages);
        Assert.Contains("PractitionerDirectoryPage.razor", pages);

        // Every name in both tables must be a page the sweep actually found. A table entry for a page
        // that no longer exists is a classification nobody can violate — it would quietly shrink what
        // the guard covers while the guard stayed green.
        var stale = EdgesOwed.Keys.Concat(Terminal.Keys)
            .Where(name => !pages.Contains(name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            stale.Length == 0,
            $"Named in the discovery-graph tables but not found in the funnel: {string.Join(", ", stale)}. "
            + "Delete the entry, or fix the sweep.");
    }

    // #3726 — the sweep moved to PublicPageSweep, shared with SitemapCoverageTests. It had been copied
    // verbatim into that guard, which meant the instrument BOTH guards depend on existed twice: each
    // one's "does the sweep still see the surface" control vouched only for its own copy, so a moved
    // directory could blind one while the other stayed green. Scoped to the storefront folder here
    // deliberately — this guard is about the funnel, not about every anonymous page.
    private static IEnumerable<string> AnonymousPublicPages() =>
        PublicPageSweep.AnonymousPageFiles(PublicPageSweep.StorefrontRoot);
}
