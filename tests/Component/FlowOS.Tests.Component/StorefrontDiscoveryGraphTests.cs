using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Shop;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #3720 — the public discovery graph (page-canon.md §6 → "The graph is the canon").
//
// Five edges were missing AT THE SAME TIME, on four pages that each rendered correctly and each
// passed their own review. That is the shape of the defect and it dictates the shape of this suite:
//
// · The assertions read the page's COMPLETE LINK LIST, not a selector. A test that asserts
//   `.sh-page` exists passes only for the markup written today and says nothing about whether a
//   visitor can get anywhere; the live measurement that found all five read every rendered <a href>
//   on each page, which is why it found them at once. Restructure the markup freely — these hold.
// · Every "the link is there" assertion carries the list it was found in, so a failure prints where
//   the visitor could actually go instead of just "expected true".
// · An edge is not a property of one page, so these live together rather than one per page suite.
//   The coverage guard in tests/Architecture (StorefrontDiscoveryGraphCoverageTests) fails when a
//   new storefront route appears that this file does not name.
//
// The directory → front-door edge is asserted in PractitionerDirectoryPageTests
// (Studios_RenderOneRowPerStudio_LinkingToItsFrontDoor) where that page's harness already lives.
public sealed class StorefrontDiscoveryGraphTests : FlowOSTestContext
{
    private const string StudioSlug = "demo-studio";
    private const string ActorSlug = "testova-praktykynia";

    private static IReadOnlyList<string> LinkList<T>(IRenderedComponent<T> cut) where T : Microsoft.AspNetCore.Components.IComponent =>
        [.. cut.FindAll("a[href]").Select(a => a.GetAttribute("href")!)];

    private static void AssertLinks(IReadOnlyList<string> links, string expected, string edge)
        => Assert.True(
            links.Contains(expected),
            $"Missing discovery edge — {edge}.\nExpected an <a href> to: {expected}\nThe page's whole link list was:\n  {string.Join("\n  ", links)}");

    private static void AssertDoesNotLink(IReadOnlyList<string> links, string unexpected, string why)
        => Assert.False(
            links.Contains(unexpected),
            $"{why}\nUnexpectedly found: {unexpected}\nThe page's whole link list was:\n  {string.Join("\n  ", links)}");

    // ── studio front door → its published pages ────────────────────────────────────────────────

    [Fact]
    public void StudioFrontDoor_LinksToEachPublishedContentPage()
    {
        var content = new FakePublicContentClient
        {
            Links =
            [
                new StudioContentPageLink("Про студію", $"/pages/{StudioSlug}/about"),
                new StudioContentPageLink("Правила", $"/pages/{StudioSlug}/rules"),
            ],
        };
        Services.AddSingleton<IStudioPublicHomeClient>(new FakeStudioPublicHomeClient());
        Services.AddSingleton<IPublicContentClient>(content);

        var cut = Render<StudioPublicHomePage>(p => p.Add(c => c.Slug, StudioSlug));

        cut.WaitForAssertion(() =>
        {
            var links = LinkList(cut);
            AssertLinks(links, $"/pages/{StudioSlug}/about", "the studio front door owes a link to each page it has published");
            AssertLinks(links, $"/pages/{StudioSlug}/rules", "the studio front door owes a link to each page it has published");
        });
    }

    // #5690/#5695 — the eyebrow back-edge to the directory. Found missing from this suite in peer
    // review after #5694 (the eyebrow itself) had already merged: the eyebrow was implemented and
    // live-verified, but the suite built specifically to catch a missing discovery-graph edge (#3720)
    // was not updated to assert it.
    [Fact]
    public void StudioFrontDoor_LinksBackToTheDirectory()
    {
        Services.AddSingleton<IStudioPublicHomeClient>(new FakeStudioPublicHomeClient());
        Services.AddSingleton<IPublicContentClient>(new FakePublicContentClient());

        var cut = Render<StudioPublicHomePage>(p => p.Add(c => c.Slug, StudioSlug));

        cut.WaitForAssertion(() =>
            AssertLinks(LinkList(cut), "/practitioners",
                "the eyebrow above the hero — a visitor arriving at a studio's front door must be able to get back to the directory, not just onward into it (page-canon §3)"));
    }

    // The control for the test above: the region is absent because there is nothing published, NOT
    // because the page failed to render its content regions at all. Without this, "no page links" would
    // pass for a page that rendered nothing.
    [Fact]
    public void StudioFrontDoor_WithNoPublishedPages_RendersNoPagesRegion_WhileStillRenderingItsOtherEdges()
    {
        Services.AddSingleton<IStudioPublicHomeClient>(new FakeStudioPublicHomeClient());
        Services.AddSingleton<IPublicContentClient>(new FakePublicContentClient { Links = [] });

        var cut = Render<StudioPublicHomePage>(p => p.Add(c => c.Slug, StudioSlug));

        cut.WaitForAssertion(() =>
        {
            var links = LinkList(cut);
            // The page IS alive and IS linking onward — so the absence below is about publication state.
            AssertLinks(links, $"/s/{StudioSlug}/classes", "the front door's primary CTA");
            Assert.Empty(cut.FindAll(".sh-pages"));
            Assert.DoesNotContain(links, l => l.StartsWith($"/pages/{StudioSlug}/", StringComparison.Ordinal));
        });
    }

    // ── studio front door → its teachers' public profiles ──────────────────────────────────────

    // #3728/page-canon §6 edge table — the one edge this file did not actually exercise before: the
    // fixture above (`FakeStudioPublicHomeClient`) has always seeded an EMPTY teacher list, so a graph
    // sweep run against it could never have told a built edge from a missing one. Give it one linked
    // teacher with a slug so the edge is actually load-bearing here, not merely documented in the table.
    [Fact]
    public void StudioFrontDoor_LinksToALinkedTeachersPublicProfile()
    {
        Services.AddSingleton<IStudioPublicHomeClient>(new FakeStudioPublicHomeClient(
            teachers: [new StudioPublicTeacher(Guid.NewGuid(), "Тестова", Guid.NewGuid(), null, "testova-praktykynia")]));
        Services.AddSingleton<IPublicContentClient>(new FakePublicContentClient());

        var cut = Render<StudioPublicHomePage>(p => p.Add(c => c.Slug, StudioSlug));

        cut.WaitForAssertion(() =>
            AssertLinks(LinkList(cut), "/p/testova-praktykynia",
                "a studio's page lists its teachers — and the discovery graph owes each a link to their public profile"));
    }

    // ── class list → studio front door ────────────────────────────────────────────────────────

    [Fact]
    public void StudioClassList_LinksBackToTheStudioFrontDoor()
    {
        Services.AddSingleton<IStudioPublicHomeClient>(new FakeStudioPublicHomeClient());
        Services.AddSingleton<IPublicScheduleClient>(ScheduleWithOneOpenClass());

        var cut = Render<StudioClassesPage>(p => p.Add(c => c.Slug, StudioSlug));

        cut.WaitForAssertion(() =>
            AssertLinks(LinkList(cut), $"/s/{StudioSlug}",
                "a visitor can land on the schedule directly (an old Instagram link, a search result) and must be able to reach the studio"));
    }

    // The empty schedule is where this edge matters most and was least visible: with no classes the
    // header's name-link is the only carrier, and it has no decoration at rest, so the empty state's
    // own action was a visitor's only visible way onward — and it pointed at the platform root.
    [Fact]
    public void StudioClassList_WhenEmpty_SendsTheVisitorToTheStudio_NotToThePlatformRoot()
    {
        Services.AddSingleton<IStudioPublicHomeClient>(new FakeStudioPublicHomeClient());
        Services.AddSingleton<IPublicScheduleClient>(ScheduleWithNoClasses());

        var cut = Render<StudioClassesPage>(p => p.Add(c => c.Slug, StudioSlug));

        cut.WaitForAssertion(() =>
        {
            var action = cut.Find(".cls-empty-action");
            Assert.Equal($"/s/{StudioSlug}", action.GetAttribute("href"));
            AssertDoesNotLink([action.GetAttribute("href")!], "/",
                "an empty schedule must not walk a visitor who came for this studio out of it.");
        });
    }

    // ── shop → studio front door (#4765) ──────────────────────────────────────────────────────

    [Fact]
    public void Shop_LinksBackToTheStudioFrontDoor()
    {
        Services.AddSingleton<IPublicShopClient>(ShopWithOneProduct());
        Services.AddSingleton<IStudioPublicHomeClient>(new FakeStudioPublicHomeClient());
        Renderer.SetRendererInfo(new Microsoft.AspNetCore.Components.RendererInfo("Server", isInteractive: true));

        var cut = Render<StudioShopPage>(p => p.Add(c => c.Slug, StudioSlug));

        cut.WaitForAssertion(() =>
            AssertLinks(LinkList(cut), $"/s/{StudioSlug}",
                "a visitor can land on the shop directly (an old Instagram link, a search result) and must be able to reach the studio"));
    }

    // Same rule the empty class schedule owes (#3720): with nothing to show, the header link is the
    // only carrier and has no decoration at rest, so the empty state's own action must not walk a
    // visitor who came for this studio's shop out of it entirely.
    [Fact]
    public void Shop_WhenEmpty_SendsTheVisitorToTheStudio_NotToThePlatformRoot()
    {
        Services.AddSingleton<IPublicShopClient>(ShopWithNoProducts());
        Services.AddSingleton<IStudioPublicHomeClient>(new FakeStudioPublicHomeClient());
        Renderer.SetRendererInfo(new Microsoft.AspNetCore.Components.RendererInfo("Server", isInteractive: true));

        var cut = Render<StudioShopPage>(p => p.Add(c => c.Slug, StudioSlug));

        cut.WaitForAssertion(() =>
        {
            var action = cut.Find(".shp-empty-action");
            Assert.Equal($"/s/{StudioSlug}", action.GetAttribute("href"));
            AssertDoesNotLink([action.GetAttribute("href")!], "/",
                "an empty shop must not walk a visitor who came for this studio out of it.");
        });
    }

    // ── tenant content page → studio front door ───────────────────────────────────────────────

    [Fact]
    public void TenantContentPage_LinksBackToTheStudioItBelongsTo()
    {
        Services.AddSingleton<IPublicContentClient>(new FakePublicContentClient
        {
            Page = ContentPage("about", "Про студію") with { TenantName = "Demo Studio" },
        });

        var cut = Render<PublicContentPage>(p => p
            .Add(c => c.TenantSlug, StudioSlug)
            .Add(c => c.Slug, "about"));

        cut.WaitForAssertion(() =>
            AssertLinks(LinkList(cut), $"/s/{StudioSlug}",
                "the tenant-name eyebrow is this page's only route to the studio whose page it is"));
    }

    // ── membership purchase → the studio it belongs to ─────────────────────────────────────────

    // #3741 — the edge `StorefrontDiscoveryGraphCoverageTests.EdgesOwed` claims for this route, asserted
    // where it can actually be measured: in rendered markup. The coverage guard only reads a dictionary, so
    // without this the entry is a promise the suite never checks.
    //
    // Asserted on a REFUSAL state on purpose. The spec requires the back-link in every state, and the states
    // most likely to lose it are the ones that render least — a page that shows the way back only when it has
    // something to sell strands the visitor exactly when they need it.
    [Fact]
    public void MembershipPurchase_LinksBackToTheStudioFrontDoor_EvenWhenThePlanIsGone()
    {
        Services.AddScoped<FlowOS.Web.Memberships.IMembershipPurchaseClient>(
            _ => new NoPlanPurchaseClient());
        Services.AddScoped<FlowOS.Web.Errors.IErrorPageIdentityClient>(_ => new NoIdentityClient());

        var cut = Render<FlowOS.Web.Components.Pages.Public.MembershipPurchasePage>(p => p
            .Add(c => c.Slug, StudioSlug)
            .Add(c => c.PlanId, Guid.NewGuid()));

        cut.WaitForAssertion(() =>
            AssertLinks(LinkList(cut), $"/s/{StudioSlug}",
                "the studio-name back-link is this conversion route's only way back into the storefront"));
    }

    // The refusal states never reach the «Для кого» row, so the identity read is never asked — the page only needs it to resolve.
    private sealed class NoIdentityClient : FlowOS.Web.Errors.IErrorPageIdentityClient
    {
        public Task<FlowOS.Web.Errors.SignedInIdentity?> GetAsync(Guid userId, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Web.Errors.SignedInIdentity?>(null);
    }

    // Answers "no such plan for this studio" — the state that renders the least markup.
    private sealed class NoPlanPurchaseClient : FlowOS.Web.Memberships.IMembershipPurchaseClient
    {
        public Task<FlowOS.Modules.Memberships.Application.Queries.MembershipPurchaseDto> RequestGiftPurchaseAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid clientId, Guid planId, FlowOS.Modules.Memberships.Application.Commands.MembershipGiftIntent gift, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Memberships.Application.Queries.BuyerGiftPurchase?> GetBuyerGiftPurchaseAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid purchaseId, Guid planId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId buyer, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Memberships.StorefrontPurchaseContext?> GetPurchaseContextAsync(
            string tenantSlug, Guid planId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId? viewer, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Web.Memberships.StorefrontPurchaseContext?>(
                new FlowOS.Web.Memberships.StorefrontPurchaseContext(
                    new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(Guid.NewGuid()),
                    "Demo Studio", null, true, null));

        public Task<Guid?> FindClientIdAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, PlatformActorId actorId,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Guid> ResolveClientIdAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, PlatformActorId actorId,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<FlowOS.Modules.Memberships.Application.Queries.MembershipDto?> GetUsableMembershipAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Memberships.Application.Queries.MembershipDto?> GetActiveMembershipAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid membershipId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Memberships.Application.Queries.MembershipPurchaseDto?> GetLatestPurchaseForPlanAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid clientId, Guid planId, bool gift, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Memberships.Application.Queries.MembershipPurchaseDto?> GetPurchaseStateAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid purchaseId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Memberships.Application.Queries.MembershipPurchaseDto> RequestPurchaseAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid clientId, Guid planId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Payments.Application.Commands.OnlineCheckoutResult?> ResumeCheckoutAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, string orderId, string callbackUrl,
            string returnUrl, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<FlowOS.Modules.Payments.Application.Commands.OnlineCheckoutResult> StartCheckoutAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, PlatformActorId payer, string orderId,
            long amountKopecks, string description, string callbackUrl, string monobankWebHookUrl, string returnUrl,
            CancellationToken cancellationToken, bool isGift = false) => throw new NotSupportedException();
    }

    // The eyebrow is the carrier of that edge, so a page whose tenant name is missing must not silently
    // lose the way back — this records what today's behaviour actually is (the edge goes with it).
    [Fact]
    public void TenantContentPage_WithoutATenantName_HasNoBackLink_AndSoNoBackEdge()
    {
        Services.AddSingleton<IPublicContentClient>(new FakePublicContentClient
        {
            Page = ContentPage("about", "Про студію"),
        });

        var cut = Render<PublicContentPage>(p => p
            .Add(c => c.TenantSlug, StudioSlug)
            .Add(c => c.Slug, "about"));

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".pub-content-back"));
            AssertDoesNotLink(LinkList(cut), $"/s/{StudioSlug}",
                "documented, not desired: the back-edge rides on the tenant name («‹ <space name>», board ContentPage), so a page with no tenant name has none.");
        });
    }

    // ── practitioner profile → their published pages ──────────────────────────────────────────

    [Fact]
    public void PractitionerProfile_LinksToEachPublishedPage()
    {
        var profile = Profile();
        Services.AddSingleton<IPractitionerClient>(PractitionerReturning(profile));
        Services.AddSingleton<IPersonAvatarClient>(Substitute.For<IPersonAvatarClient>());
        Services.AddSingleton<IFollowClient>(new NullFollowClientForGraph());
        Services.AddSingleton<IPublicPlatformContentClient>(new FakePublicPlatformContentClient
        {
            Links = [new PublicContentPageLink("pro-zasnovnytsyu", "Про засновницю")],
        });

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, ActorSlug));

        cut.WaitForAssertion(() =>
            AssertLinks(LinkList(cut), $"/p/{ActorSlug}/pages/pro-zasnovnytsyu",
                "measured live on staging: a founder's published bio was reachable only by typing its URL"));
    }

    // #5690/#5695 — the back-edge to the directory (see StudioFrontDoor_LinksBackToTheDirectory above for the
    // same edge on the sibling storefront and why this suite needed it). #8387 — the eyebrow link is gone with
    // board PublicProfile; D19-S5 draws the edge as the small «на flowOS» under the main button, which leads to
    // the catalog.
    [Fact]
    public void PractitionerProfile_LinksBackToTheDirectory()
    {
        Services.AddSingleton<IPractitionerClient>(PractitionerReturning(Profile()));
        Services.AddSingleton<IPersonAvatarClient>(Substitute.For<IPersonAvatarClient>());
        Services.AddSingleton<IFollowClient>(new NullFollowClientForGraph());
        Services.AddSingleton<IPublicPlatformContentClient>(new FakePublicPlatformContentClient());

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, ActorSlug));

        cut.WaitForAssertion(() =>
            AssertLinks(LinkList(cut), "/practitioners",
                "the «на flowOS» line under the hero's main button (D19-S5) — a visitor arriving at a practitioner's profile must be able to get back to the directory, not just onward into it (page-canon §3)"));
    }

    // The pages edge did NOT get shipped by overloading «Заняття»/«Студії» — neither means "pages". This
    // pins that the pages edge coexists with the (now real, #4087) Sessions/Studios edges rather than
    // one having consumed the other's slot.
    [Fact]
    public void PractitionerProfile_PagesEdge_DoesNotConsumeTheSessionsOrStudiosEdges()
    {
        Services.AddSingleton<IPractitionerClient>(PractitionerReturning(Profile()));
        Services.AddSingleton<IPersonAvatarClient>(Substitute.For<IPersonAvatarClient>());
        Services.AddSingleton<IFollowClient>(new NullFollowClientForGraph());
        Services.AddSingleton<IPublicPlatformContentClient>(new FakePublicPlatformContentClient
        {
            Links = [new PublicContentPageLink("pro-zasnovnytsyu", "Про засновницю")],
        });

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, ActorSlug));

        cut.WaitForAssertion(() =>
            AssertLinks(LinkList(cut), $"/p/{ActorSlug}/pages/pro-zasnovnytsyu", "the pages edge"));
    }

    // #4087 — the FlowPlate's Заняття/Студії keys were reserved-disabled placeholders with no data
    // binding since page creation (#531/#532); this is the regression test #1753 should have had on
    // the PUBLIC page (its own closing PR #1756 only ever touched the practitioner's own settings view).
    [Fact]
    public void PractitionerProfile_WithUpcomingClassAndActiveStudio_LinksToBoth()
    {
        var profile = Profile();
        Services.AddSingleton<IPractitionerClient>(PractitionerReturning(profile));
        Services.AddSingleton<IPersonAvatarClient>(Substitute.For<IPersonAvatarClient>());
        Services.AddSingleton<IFollowClient>(new NullFollowClientForGraph());
        Services.AddSingleton<IPublicPlatformContentClient>(new FakePublicPlatformContentClient { Links = [] });

        var slotId = Guid.NewGuid();
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient
        {
            Sessions = [new PublicPractitionerSessionDto(slotId, StudioSlug, "Синтез", "Hatha", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1))],
        });
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Active = [new CollaborationDto(Guid.NewGuid(), Guid.NewGuid(), profile.ActorId, profile.Id, "Active", false, "Синтез", StudioSlug)],
        });

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, ActorSlug));

        cut.WaitForAssertion(() =>
        {
            // #7319 3b-2 — a studio class books in the sheet over this page, so the Sessions edge is the page's own `?book=` address.
            AssertLinks(LinkList(cut), $"/p/{ActorSlug}?book={slotId}", "the Sessions edge (#4087)");
            AssertLinks(LinkList(cut), $"/s/{StudioSlug}", "the Where-I-teach edge (#4087)");
        });
    }

    // #4763 — the gallery used to render after Sessions/Where I teach (#4087 inserted those two
    // regions before it instead of after it), which read as booking content outranking the
    // practitioner's own identity photos. Both edges have to actually be present here — otherwise a
    // page that dropped Sessions/Studios entirely would pass this ordering check too.
    // D52-X75a (#12481): nothing of the gallery under the hero on the phone — its photos are the hero's swipe; the «Галерея» tab is the desktop frame's.
    [Fact]
    public void PractitionerProfile_OnThePhone_HasNoGalleryUnderTheHero_AndItsPhotosAreTheHeroPager()
    {
        var profile = Profile() with { GalleryRefs = ["p.gallery.one"] };
        Services.AddSingleton<IPractitionerClient>(PractitionerReturning(profile));
        Services.AddSingleton<IPersonAvatarClient>(Substitute.For<IPersonAvatarClient>());
        Services.AddSingleton<IFollowClient>(new NullFollowClientForGraph());
        Services.AddSingleton<IPublicPlatformContentClient>(new FakePublicPlatformContentClient { Links = [] });
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient
        {
            Sessions = [new PublicPractitionerSessionDto(Guid.NewGuid(), StudioSlug, "Синтез", "Hatha", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1))],
        });
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Active = [new CollaborationDto(Guid.NewGuid(), Guid.NewGuid(), profile.ActorId, profile.Id, "Active", false, "Синтез", StudioSlug)],
        });

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, ActorSlug));

        cut.WaitForAssertion(() =>
        {
            var sessionsAt = cut.Markup.IndexOf("pub-sessions-section", StringComparison.Ordinal);
            var studiosAt = cut.Markup.IndexOf("pub-studios-section", StringComparison.Ordinal);

            Assert.True(sessionsAt >= 0 && studiosAt >= 0, $"The regions that stay must render for the absence below to mean anything. sessions={sessionsAt} studios={studiosAt}");
            Assert.DoesNotContain("pub-gallery-section", cut.Markup);
            Assert.DoesNotContain("pub-gallery", cut.Markup);
            Assert.Contains("/media/p.gallery.one", cut.Markup);
        });
    }

    // #6756 — a «Студії» row leads with the studio's logo; a logo-less studio falls back to its initial.
    // One studio per direction in the same render, so neither branch passes by fixture accident.
    // FlowAvatar's photo variant is an SVG <image href>, never an HTML <img>.
    [Fact]
    public void PractitionerProfile_StudioRow_ShowsTheLogo_AndTheInitialWithoutOne()
    {
        var profile = Profile();
        Services.AddSingleton<IPractitionerClient>(PractitionerReturning(profile));
        Services.AddSingleton<IPersonAvatarClient>(Substitute.For<IPersonAvatarClient>());
        Services.AddSingleton<IFollowClient>(new NullFollowClientForGraph());
        Services.AddSingleton<IPublicPlatformContentClient>(new FakePublicPlatformContentClient { Links = [] });
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient { Sessions = [] });
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Active =
            [
                new CollaborationDto(Guid.NewGuid(), Guid.NewGuid(), profile.ActorId, profile.Id, "Active", false, "Синтез", StudioSlug, TenantLogoRef: "t.logo123"),
                new CollaborationDto(Guid.NewGuid(), Guid.NewGuid(), profile.ActorId, profile.Id, "Active", false, "Простір", "prostir"),
            ],
        });

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, ActorSlug));

        cut.WaitForAssertion(() =>
        {
            var marks = cut.FindAll(".pub-shell .pub-studio-row .pub-studio-av");
            Assert.Equal(2, marks.Count);
            Assert.Equal("/media/t.logo123", marks[0].QuerySelector("img")!.GetAttribute("src"));
            Assert.Null(marks[1].QuerySelector("img"));
            Assert.Contains("П", marks[1].TextContent);
        });
    }

    // #4903 — the session's studio's trial-class offer mark, once on the heading line (spec § Session row, #6745).
    [Fact]
    public void PractitionerProfile_WithATrialOfferingSessionStudio_ShowsTheTrialMarkOnTheHeading()
    {
        var profile = Profile();
        Services.AddSingleton<IPractitionerClient>(PractitionerReturning(profile));
        Services.AddSingleton<IPersonAvatarClient>(Substitute.For<IPersonAvatarClient>());
        Services.AddSingleton<IFollowClient>(new NullFollowClientForGraph());
        Services.AddSingleton<IPublicPlatformContentClient>(new FakePublicPlatformContentClient { Links = [] });

        var slotId = Guid.NewGuid();
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient
        {
            Sessions =
            [
                new PublicPractitionerSessionDto(
                    slotId, StudioSlug, "Синтез", "Hatha", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
                    new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null)),
            ],
        });
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient { Active = [] });

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, ActorSlug));

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".pub-sessions-head .pub-sessions-trial"));
            Assert.Empty(cut.FindAll(".pub-session-trial"));
            Assert.Contains("First class free", cut.Markup);
        });
    }

    // No classes, no active collaboration — genuinely nothing to show, matching Сторінки's own
    // absent-not-disabled posture (page-canon precedent this feature follows).
    [Fact]
    public void PractitionerProfile_WithNoClassesOrStudios_RendersNeitherSectionAndNoDisabledKeys()
    {
        Services.AddSingleton<IPractitionerClient>(PractitionerReturning(Profile()));
        Services.AddSingleton<IPersonAvatarClient>(Substitute.For<IPersonAvatarClient>());
        Services.AddSingleton<IFollowClient>(new NullFollowClientForGraph());
        Services.AddSingleton<IPublicPlatformContentClient>(new FakePublicPlatformContentClient { Links = [] });
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient { Sessions = [] });
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient { Active = [] });

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, ActorSlug));

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".pub-sessions-section"));
            Assert.Empty(cut.FindAll(".pub-studios-section"));
            Assert.Empty(cut.FindAll(".pub-ak[disabled]"));
        });
    }

    private sealed class FakePublicScheduleClient : IPublicScheduleClient
    {
        public Task<FlowOS.Web.Scheduling.CatalogSchedule> GetCatalogScheduleAsync(FlowOS.Web.Scheduling.CatalogScheduleRequest request, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Scheduling.CatalogSchedule(new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>(), new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>()));

        public IReadOnlyList<PublicPractitionerSessionDto> Sessions { get; set; } = [];

        public Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
            string tenantSlug, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<PublicPractitionerSessionDto>> GetUpcomingClassesByInstructorAsync(
            Guid instructorActorId, CancellationToken cancellationToken) => Task.FromResult(Sessions);

        public Task<(string? StudioName, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial)> GetPublicCalendarAsync(
            string tenantSlug, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PublicSlotLookup> GetSlotDetailAsync(
            string tenantSlug, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<StudioNapProfile?> GetStudioNapProfileAsync(
            string tenantSlug, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string?> GetStudioFeedSubscribeUrlAsync(
            string tenantSlug, string webhookBaseUrl, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeCollaborationClient : ICollaborationClient
    {
        public IReadOnlyList<CollaborationDto> Active { get; set; } = [];

        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(Active);
        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CollaborationDto> InviteAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty invitedBy, CancellationToken cancellationToken,
            Guid? targetStudioInstructorId = null) => throw new NotSupportedException();
        public Task<CollaborationDto> AcceptAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty acceptedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CollaborationDto> DeclineAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty declinedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CollaborationDto> WithdrawAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty withdrawnBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CollaborationDto> PauseAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty pausedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CollaborationDto> ResumeAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty resumedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<CollaborationDto> EndAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, string reasonCode, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty endedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CollaborationDto> GrantPorukaAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, bool isEmergingTalent, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty grantedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private static PublicContentPageDto ContentPage(string slug, string title)
        => new(slug, title, [], title, title, null, null, DateTimeOffset.UtcNow);

    private static PublicPractitionerProfileDto Profile()
        => new(Guid.NewGuid(), Guid.NewGuid(), "Marharyta Mykhalchenko", ActorSlug, [], [], null);

    // NSubstitute rather than a hand-written double for these two: both interfaces are broad, and every
    // member this suite does not call would be a NotSupportedException stub adding nothing.
    private static IPractitionerClient PractitionerReturning(PublicPractitionerProfileDto profile)
    {
        var client = Substitute.For<IPractitionerClient>();
        client.GetPublicProfileBySlugAsync(ActorSlug, Arg.Any<CancellationToken>()).Returns(profile);
        return client;
    }

    private static IPublicScheduleClient ScheduleWithNoClasses()
    {
        var client = Substitute.For<IPublicScheduleClient>();
        client.GetPublicCalendarAsync(StudioSlug, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(("Demo Studio", (IReadOnlyList<PublicClassSlot>)[], TrialClassPolicyResult.Disabled));
        return client;
    }

    private static IPublicScheduleClient ScheduleWithOneOpenClass()
    {
        var client = Substitute.For<IPublicScheduleClient>();
        var slot = new PublicClassSlot(
            Guid.NewGuid(), "Hatha", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            10, 2, PublicClassStatus.Open, 50_000);
        client.GetPublicCalendarAsync(StudioSlug, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(("Demo Studio", (IReadOnlyList<PublicClassSlot>)[slot], TrialClassPolicyResult.Disabled));
        return client;
    }

    private static IPublicShopClient ShopWithNoProducts()
    {
        var client = Substitute.For<IPublicShopClient>();
        client.GetPublicProductsAsync(StudioSlug, Arg.Any<CancellationToken>())
            .Returns(("Demo Studio", (IReadOnlyList<ProductDto>)[]));
        return client;
    }

    private static IPublicShopClient ShopWithOneProduct()
    {
        var client = Substitute.For<IPublicShopClient>();
        var product = new ProductDto(Guid.NewGuid(), "Yoga Mat", "Equipment", 50_000, 10, IsAvailable: true, ImageRef: null);
        client.GetPublicProductsAsync(StudioSlug, Arg.Any<CancellationToken>())
            .Returns(("Demo Studio", (IReadOnlyList<ProductDto>)[product]));
        return client;
    }

    private sealed class FakePublicContentClient : IPublicContentClient
    {
        public PublicContentPageDto? Page { get; set; }
        public IReadOnlyList<StudioContentPageLink> Links { get; set; } = [];

        public Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(
            string tenantSlug, string slug, CancellationToken cancellationToken) => Task.FromResult(Page);

        public Task<IReadOnlyList<StudioContentPageLink>> ListPublishedPagesAsync(
            string tenantSlug, CancellationToken cancellationToken) => Task.FromResult(Links);
    }

    private sealed class FakePublicPlatformContentClient : IPublicPlatformContentClient
    {
        public IReadOnlyList<PublicContentPageLink> Links { get; set; } = [];

        public Task<PublicContentPageDto?> GetPublishedPageAsync(
            PlatformActorId actorId, string pageSlug, CancellationToken ct)
            => Task.FromResult<PublicContentPageDto?>(null);

        public Task<IReadOnlyList<PublicContentPageLink>> ListPublishedPagesAsync(
            PlatformActorId actorId, CancellationToken ct) => Task.FromResult(Links);
    }

    private sealed class FakeStudioPublicHomeClient(IReadOnlyList<StudioPublicTeacher>? teachers = null) : IStudioPublicHomeClient
    {
        public Task<StudioPublicHome?> GetAsync(string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<StudioPublicHome?>(new StudioPublicHome(
                "Demo Studio", tenantSlug, "вул. Прикладна, 1", "Київ", null, null, [], teachers ?? [], []));
    }

    private sealed class NullFollowClientForGraph : IFollowClient
    {
        public Task<bool> IsFollowingTeacherAsync(PlatformActorId s, PlatformActorId t, CancellationToken c) => Task.FromResult(false);
        public Task SetFollowingTeacherAsync(PlatformActorId s, PlatformActorId t, bool f, CancellationToken c) => Task.CompletedTask;
        public Task<bool> IsFollowingStudioAsync(PlatformActorId s, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId t, CancellationToken c) => Task.FromResult(false);
        public Task SetFollowingStudioAsync(PlatformActorId s, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId t, bool f, CancellationToken c) => Task.CompletedTask;
        public Task<bool> IsFollowingActorAsync(PlatformActorId f, PlatformActorId d, CancellationToken c) => Task.FromResult(false);
        public Task SetFollowingActorAsync(PlatformActorId f, PlatformActorId d, bool follow, CancellationToken c) => Task.CompletedTask;
        public Task<bool> FollowsAnyoneAsync(PlatformActorId f, CancellationToken c) => Task.FromResult(false);
    }
}
