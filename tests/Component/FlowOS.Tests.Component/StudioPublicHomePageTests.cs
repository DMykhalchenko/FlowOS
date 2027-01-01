using System.Globalization;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Presentation;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #3745 — the launch-window booking-acceptance gate on the studio front door (/s/{Slug}): the schedule
// stays visible, but while `Tenant.BookingOpensAtUtc` is in the future no row links into a booking flow
// the server would refuse, the CTA reads as a look rather than an ask, and an honest opens-at line
// appears. Every negative here carries its control in the same file, the discipline
// StudioPublicHomeClientTests already documents: an "absent" assertion must fail for a client that
// simply rendered nothing.
public sealed class StudioPublicHomePageTests : FlowOSTestContext
{
    private const string Slug = "demo-studio";

    private IRenderedComponent<StudioPublicHomePage> RenderPage(
        bool isBookingOpen = true, DateTimeOffset? bookingOpensAtUtc = null,
        StudioPublicTeacher[]? teachers = null, MembershipPlanDto[]? plans = null, string? logoRef = null,
        TrialClassPolicyResult? trial = null, string? about = null, string[]? galleryImages = null,
        StudioPublicTeacher[]? rentingTeachers = null, string? telephone = null, string? mapUrl = null,
        StudioPublicConditions? conditions = null, string? navigateTo = null, StudioPublicHall[]? halls = null,
        StudioPublicSocialLink[]? socials = null, string? addressNote = null, OperatingMode mode = OperatingMode.Rental, CatalogRental? rental = null,
        StudioContentPageLink[]? pages = null, string? street = "вул. Прикладна, 1", FlowOS.Web.SEO.StudioBusinessFacts? business = null,
        bool shop = false, params AvailableSlotDto[] slots)
    {
        Services.AddSingleton<IStudioPublicHomeClient>(
            new FakeStudioPublicHomeClient(slots, teachers ?? [], plans ?? [], isBookingOpen, bookingOpensAtUtc, logoRef, trial, about, galleryImages, rentingTeachers, telephone, mapUrl, conditions, halls, socials, addressNote, business: business, mode: mode, rental: rental, street: street, shop: shop));
        Services.AddSingleton<IPublicContentClient>(new FakePublicContentClient(pages ?? []));
        if (navigateTo is not null)
            Services.GetRequiredService<NavigationManager>().NavigateTo(navigateTo);
        return Render<StudioPublicHomePage>(p => p.Add(c => c.Slug, Slug));
    }

    // #8043 — the guest who could not book with «Абонемент» lands with both frames' plans open and the line that says nothing is booked.
    [Theory]
    [InlineData("?sheet=plans&tab=plans&handoff=1", 2)]
    [InlineData("?sheet=plans&tab=plans", 0)]
    public void PlansHandoffNote_IsSaidOnlyAfterTheHandoff(string query, int notes)
    {
        var cut = RenderPage(plans: [Plan(Guid.NewGuid())], navigateTo: $"/s/{Slug}{query}");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll(".spl-list").Count);
            Assert.Equal(notes, cut.FindAll("p.spl-note[role=status]").Count);
        });
    }

    // #13976 — beneath a booking the form on top has the link, and for the owner of the class: two windows would name two owners.
    [Theory]
    [InlineData(false, 2, 1)]
    [InlineData(true, 0, 0)]
    public void TheAdPrivacyLink_StandsOnThePage_ButNotBeneathABooking(bool embedded, int links, int windows)
    {
        Services.AddSingleton<FlowOS.Web.Integrations.IAdPrivacyClient>(new FakeAdPrivacyClient { Owner = new("space:1", "Простір Дихання", false, "click") });
        RenderPage();

        var cut = Render<StudioPublicHomePage>(p => p.Add(c => c.Slug, Slug).Add(c => c.Embedded, embedded));

        cut.WaitForAssertion(() => Assert.Equal(links, cut.FindAll(".apl-key").Count));
        Assert.Equal(windows, cut.FindComponents<FlowOS.Web.Components.Shared.AdPrivacyWindow>().Count);
    }

    // <HeadContent> reaches the markup only alongside a <HeadOutlet> (StudioClassesPageTests, #3963).
    private IRenderedComponent<IComponent> RenderPageWithHead(string? telephone = null, string? mapUrl = null, FlowOS.Web.SEO.StudioBusinessFacts? business = null)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IStudioPublicHomeClient>(
            new FakeStudioPublicHomeClient([], [], [], true, null, telephone: telephone, mapUrl: mapUrl, business: business));
        Services.AddSingleton<IPublicContentClient>(new FakePublicContentClient());
        return Render(builder =>
        {
            builder.OpenComponent<HeadOutlet>(0);
            builder.CloseComponent();
            builder.OpenComponent<StudioPublicHomePage>(1);
            builder.AddAttribute(2, nameof(StudioPublicHomePage.Slug), Slug);
            builder.CloseComponent();
        });
    }

    private static JsonElement? LocalBusiness(IRenderedComponent<IComponent> cut)
    {
        foreach (var script in cut.FindAll("script[type='application/ld+json']"))
        {
            var doc = JsonElement.Parse(script.TextContent);
            if (doc.GetProperty("@type").GetString() is "LocalBusiness" or "SportsActivityLocation")
                return doc;
        }

        return null;
    }

    // D32-K-E3 (DEC-292, #7532, board SpaceOff) — a SUSPENDED space is told to its visitor on its home: the phrase, the kept bookings, the contacts, the way back; never a reason. The control: with no status
    // the same page is the public not-found block.
    private sealed class SuspendedHome(PublicSpaceStatus? status) : IStudioPublicHomeClient
    {
        public Task<StudioPublicHome?> GetAsync(string tenantSlug, CancellationToken cancellationToken) => Task.FromResult<StudioPublicHome?>(null);

        public Task<PublicSpaceStatus?> GetSpaceStatusAsync(string tenantSlug, CancellationToken cancellationToken) => Task.FromResult(status);
    }

    [Fact]
    public void ASuspendedSpace_IsToldOnItsHome_WithTheContactsAndNoReason()
    {
        Services.AddSingleton<IStudioPublicHomeClient>(new SuspendedHome(new PublicSpaceStatus("Prostir", "+380441112233", "Sahaidachnoho 12", "Kyiv", null)));
        Services.AddSingleton<IPublicContentClient>(new FakePublicContentClient());

        var cut = Render<StudioPublicHomePage>(p => p.Add(c => c.Slug, Slug));

        var title = cut.Find(".sh-off-title").TextContent;
        Assert.Contains("Prostir", title, StringComparison.Ordinal);
        Assert.Contains("not taking bookings", title, StringComparison.Ordinal);
        Assert.Contains("Your bookings and payments are kept", cut.Find(".sh-off-rows").TextContent, StringComparison.Ordinal);
        Assert.Contains("+380441112233", cut.Find(".sh-off-rows").TextContent, StringComparison.Ordinal);
        Assert.Contains("Sahaidachnoho 12", cut.Find(".sh-off-rows").TextContent, StringComparison.Ordinal);
        Assert.Equal("/me/feed", cut.Find("a.sh-off-main").GetAttribute("href"));
        Assert.DoesNotContain("reason", cut.Find(".sh-off-lead").TextContent.Replace("the reason", string.Empty, StringComparison.OrdinalIgnoreCase), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(cut.FindAll(".sh-not-found"));
        Assert.Empty(cut.FindAll(".sh-class, .sh-row, .sh-tile"));
    }

    [Fact]
    public void WithNoStatus_TheSameAddressIsThePublicNotFound_AndNothingOfTheNoticeIsDrawn()
    {
        Services.AddSingleton<IStudioPublicHomeClient>(new SuspendedHome(null));
        Services.AddSingleton<IPublicContentClient>(new FakePublicContentClient());

        var cut = Render<StudioPublicHomePage>(p => p.Add(c => c.Slug, Slug));

        Assert.NotEmpty(cut.FindAll(".sh-not-found"));
        Assert.Empty(cut.FindAll(".sh-off"));
    }

    // The booking path refuses with the same words the page says (D32-K-E3: «the booking refuses with the same words»).
    [Fact]
    public void TheBookingRefusalOfASuspendedSpace_SaysTheSameWordsAsTheNotice()
    {
        var localizer = Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>();

        Assert.Contains("not taking bookings", localizer["Booking.Error.TenantSuspended"].Value, StringComparison.Ordinal);
        Assert.Contains("not taking bookings", localizer["StudioHome.Off.Title", "X"].Value, StringComparison.Ordinal);
    }

    // #7637 / DEC-343 — the front door carries LocalBusiness with the facts the hero shows.
    [Fact]
    public void FrontDoor_CarriesLocalBusiness_WithTheFactsTheHeroShows()
    {
        var cut = RenderPageWithHead(telephone: "+380441234567", mapUrl: "https://maps.example/demo");

        cut.WaitForAssertion(() => Assert.NotNull(LocalBusiness(cut)));
        var business = LocalBusiness(cut)!.Value;

        Assert.Equal("Demo Studio", business.GetProperty("name").GetString());
        Assert.EndsWith($"/s/{Slug}", business.GetProperty("url").GetString());
        Assert.Equal("вул. Прикладна, 1", business.GetProperty("address").GetProperty("streetAddress").GetString());
        Assert.Equal("Київ", business.GetProperty("address").GetProperty("addressLocality").GetString());
        Assert.Equal("+380441234567", business.GetProperty("telephone").GetString());
        Assert.Equal("https://maps.example/demo", business.GetProperty("hasMap").GetString());
    }

    // #9977 — the front door and /s/{slug}/classes describe ONE business: the same @id, the picture, the coordinates, the country, the studio's own accounts, a map link without tracking parameters, and the
    // movement-body subtype. The classes page's own test carries the same @id.
    [Fact]
    public void FrontDoor_CarriesTheBusinessAsOneEntity_WithItsPictureCoordinatesAccountsAndSubtype()
    {
        var cut = RenderPageWithHead(
            mapUrl: "https://maps.example/demo?cid=1&utm_source=ig&fbclid=x",
            business: new FlowOS.Web.SEO.StudioBusinessFacts("cover-ref", 50.4501, 30.5234, ["https://instagram.com/demo"], IsSportsActivityLocation: true));

        cut.WaitForAssertion(() => Assert.NotNull(LocalBusiness(cut)));
        var business = LocalBusiness(cut)!.Value;

        Assert.Equal("SportsActivityLocation", business.GetProperty("@type").GetString());
        Assert.EndsWith($"/s/{Slug}#business", business.GetProperty("@id").GetString());
        Assert.EndsWith("/media/cover-ref", business.GetProperty("image").GetString());
        Assert.Equal(50.4501, business.GetProperty("geo").GetProperty("latitude").GetDouble());
        Assert.Equal("UA", business.GetProperty("address").GetProperty("addressCountry").GetString());
        Assert.Equal(["https://instagram.com/demo"], business.GetProperty("sameAs").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("https://maps.example/demo?cid=1", business.GetProperty("hasMap").GetString());
    }

    // The control: a space with no telephone and no map link must not invent them — an absent field is
    // absent from the markup, not an empty string a validator would flag.
    [Fact]
    public void FrontDoor_OmitsTheFieldsTheSpaceNeverSet()
    {
        var cut = RenderPageWithHead();

        cut.WaitForAssertion(() => Assert.NotNull(LocalBusiness(cut)));
        var business = LocalBusiness(cut)!.Value;

        Assert.False(business.TryGetProperty("telephone", out _));
        Assert.False(business.TryGetProperty("hasMap", out _));
    }

    private static AvailableSlotDto Slot(Guid id) =>
        new(id, "Ранкова практика", DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(3), 10, 4);

    // A class on a studio day at a studio hour — the strip reads the studio's days, which are not UTC's.
    // #11449 — a day of the studio's strip lists its classes by start and, for classes that start together, by id: the source (a repository) answers in any order for a tie.
    [Fact]
    public void TheClassesOfOneDay_ListedByStart_AreKeptInOneOrderWhenTheyStartTogether()
    {
        var day = StudioClock.Today;
        var slots = Enumerable.Range(0, 4).Select(i => SlotOnStudioDay(day, 18, $"Клас {i}")).OrderByDescending(s => s.Id).ToArray();
        var home = new StudioPublicHome("Demo Studio", "demo", "вул. Прикладна, 1", "Київ", null, null, slots, [], [], true, null);

        var rows = StudioScheduleDays.RowsOn(home, StudioClock, day);

        Assert.Equal(slots.Select(s => s.Id).Order(), rows.Select(r => r.Id));
    }

    private AvailableSlotDto SlotOnStudioDay(DateTime studioDay, int hour, string title)
    {
        var studio = StudioClock;
        var local = studioDay.AddHours(hour);
        var guess = new DateTimeOffset(local, studio.ToDisplay(DateTimeOffset.UtcNow).Offset).ToUniversalTime();
        var utc = guess + (local - studio.ToDisplay(guess).DateTime);
        return new(Guid.NewGuid(), title, utc, utc.AddHours(1), 10, 4);
    }

    private static MembershipPlanDto Plan(Guid id, string name = "Абонемент 8", int visitCount = 8, bool isUnlimited = false, int validityDays = 60, long priceKopecks = 560000) =>
        new(id, name, visitCount, isUnlimited, validityDays, priceKopecks, IsActive: true);

    [Fact]
    public void Gated_ScheduleStillRenders_ButNoRowLinksToBooking()
    {
        var slotId = Guid.NewGuid();
        var opensAt = DateTimeOffset.UtcNow.AddDays(5);

        var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: opensAt, slots: [Slot(slotId)]);

        cut.WaitForAssertion(() =>
        {
            // The schedule stays informational — the row's own text still renders.
            Assert.Contains("Ранкова практика", cut.Markup);
            // ...but it is not a link into /s/{slug}/book/{id}.
            Assert.Empty(cut.FindAll($"a[href='/s/{Slug}/book/{slotId}']"));
        });
    }

    // D36-S1 — on the desktop frame the primary pill names the nearest class; before booking opens it is a look, not an ask, and leads nowhere.
    [Fact]
    public void Gated_TheDesktopPillReadsAsAPreview_AndLeadsNowhere()
    {
        var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: DateTimeOffset.UtcNow.AddDays(5));

        cut.WaitForAssertion(() =>
        {
            var pill = cut.Find(".pub-desk-book");
            Assert.Contains("pub-desk-book--inert", pill.ClassList);
            Assert.Equal("View schedule", pill.TextContent.Trim());
            Assert.Empty(cut.FindAll("a.pub-desk-book"));
        });
    }

    [Fact]
    public void Gated_ShowsTheHonestOpensAtLine()
    {
        var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: DateTimeOffset.UtcNow.AddDays(5), slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shd-note")));
    }

    // FlowOS#4107 — the widget rendered the generic ScheduleEmpty copy and never reached the opens-at
    // line while there happened to be zero upcoming slots yet (a pre-launch tenant's real state, e.g.
    // /s/syntez the day before its 28.08 opening) — exactly the case every other test above skips by
    // always passing at least one slot.
    [Fact]
    public void Gated_WithNoUpcomingSlots_StillShowsTheOpensAtLine()
    {
        var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: DateTimeOffset.UtcNow.AddDays(5));

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".shd-note"));
            Assert.Contains("No classes are open for booking right now.", cut.Markup);
        });
    }

    // #3763 — the gate line must say the space itself is not open yet, not only that booking isn't.
    // Both halves read the same Tenant.BookingOpensAtUtc value; a visitor must never see the two
    // dates disagree.
    [Fact]
    public void Gated_OpensAtLineNamesBothTheSpaceAndBooking()
    {
        InCulture("uk", () =>
        {
            var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: new DateTimeOffset(2026, 8, 28, 0, 0, 0, TimeSpan.Zero), slots: [Slot(Guid.NewGuid())]);

            cut.WaitForAssertion(() =>
            {
                var text = cut.Find(".shd-note").TextContent;
                Assert.Contains("Відкриття", text);
                Assert.Contains("запис на заняття", text);
                Assert.Contains("28 серпня", text);
            });
        });
    }

    private static void InCulture(string culture, Action body)
    {
        var originalUi = CultureInfo.CurrentUICulture;
        var original = CultureInfo.CurrentCulture;
        try
        {
            var ci = new CultureInfo(culture);
            CultureInfo.CurrentUICulture = ci;
            CultureInfo.CurrentCulture = ci;
            body();
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalUi;
            CultureInfo.CurrentCulture = original;
        }
    }

    // Control: a tenant nobody gated (the default) must keep booking exactly as before — the CTA reads
    // as an ask, rows link to the booking route, and no opens-at line appears.
    [Fact]
    public void Ungated_CtaAsksToBook_RowsLinkToBooking_NoOpensAtLine()
    {
        var slotId = Guid.NewGuid();

        var cut = RenderPage(isBookingOpen: true, bookingOpensAtUtc: null, slots: [Slot(slotId)]);

        cut.WaitForAssertion(() =>
        {
            var pill = cut.Find("a.pub-desk-book");
            Assert.Equal($"/s/{Slug}/book/{slotId}", pill.GetAttribute("href"));
            Assert.Equal("Book", pill.QuerySelector(".pub-desk-book-title")!.TextContent.Trim());
            // The schedule sheet (in the page, closed) carries its own chip to the same booking; the desktop row is the one with this class.
            Assert.Single(cut.FindAll($"a.shd-chip[href='/s/{Slug}/book/{slotId}']"));
            Assert.Empty(cut.FindAll(".shd-note"));
        });
    }

    // #12443 (owner 19.11) — the phone draws no «Викладачі», «Абонементи» or «Сторінки» section under the hero: each is a key that opens its
    // sheet. The sheets in the same render are the control: the teacher is on the page, only the second copy is gone.
    [Fact]
    public void ThePhonePage_DrawsNoSecondCopyOfTheSheetsUnderTheHero()
    {
        var teacher = new StudioPublicTeacher(Guid.NewGuid(), "Тестова Практикиня", Guid.NewGuid(), null, "testova-praktykynia");

        var cut = RenderPage(teachers: [teacher]);

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".sh-phone a[href$='?sheet=teachers']"));
            Assert.Single(cut.FindAll(".sh-shell a.stt-row[href='/p/testova-praktykynia']"));
            Assert.Empty(cut.FindAll("#sh-teachers, #sh-plans, .sh-shell .sh-pages"));
            Assert.Single(cut.FindAll(".sh-shell.sh-shell--bare"));
        });
    }

    [Fact]
    public void APageWithASectionUnderTheHero_KeepsTheShellsSpacing()
    {
        var cut = RenderPage(mode: OperatingMode.Rental, rental: RentalOf(), halls: [Hall("Світлий зал")], plans: [Plan(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".sh-shell #sh-plans"));
            Assert.Empty(cut.FindAll(".sh-shell--bare"));
        });
    }

    // #9878 (D52-K14 B5, board SpaceTeachers) — a teacher with no photo is a SOLID disc with the initials, linked or not; a teacher with a photo keeps the photo avatar and no disc. FlowAvatar's no-photo core fades to
    // the paper at its edge, so on a paper page the row showed a bare letter.
    [Fact]
    public void ATeacherWithoutAPhoto_IsASolidDisc_LinkedOrNot_AndAPhotoStaysAPhoto()
    {
        var linked = new StudioPublicTeacher(Guid.NewGuid(), "Мирослава Б.", Guid.NewGuid(), null, "myroslava");
        var unlinked = new StudioPublicTeacher(Guid.NewGuid(), "Олена", null, null, null);
        var photo = new StudioPublicTeacher(Guid.NewGuid(), "Анна Шевчук", Guid.NewGuid(), "/media/p.abc.def", "anna");

        var cut = RenderPage(teachers: [linked, unlinked, photo]);

        cut.WaitForAssertion(() =>
        {
            var discs = cut.FindAll(".sh-shell .stt-row .ta-disc").Select(d => d.TextContent.Trim()).ToList();
            Assert.Equal([NameInitials.Of("Мирослава Б."), NameInitials.Of("Олена")], discs);
            Assert.Single(cut.FindAll(".sh-shell .stt-row image, .sh-shell .stt-row img"), _ => true);
        });
    }

    // #5462 — the avatar slot itself (spec → region 6, "the avatar slot"): AvatarUrl renders a photo
    // at that href; its absence renders the generated initial. Two teachers in the same render, one
    // per direction, so neither branch can pass by a fixture that happens to render both.
    [Fact]
    public void TeacherAvatar_WithAnAvatarUrl_RendersThePhoto_WithoutOneRendersTheInitial()
    {
        var withPhoto = new StudioPublicTeacher(Guid.NewGuid(), "Марго", null, "/media/margo.jpg", null);
        var withoutPhoto = new StudioPublicTeacher(Guid.NewGuid(), "Олена", null, null, null);

        var cut = RenderPage(teachers: [withPhoto, withoutPhoto]);

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll(".sh-shell .stt-av");
            Assert.Equal(2, rows.Count);

            var photoSlot = rows[0];
            var img = photoSlot.QuerySelector("image");
            Assert.NotNull(img);
            Assert.Equal("/media/margo.jpg?variant=thumbnail&r=2", img!.GetAttribute("href"));
            Assert.Null(photoSlot.QuerySelector("text"));

            var initialSlot = rows[1];
            Assert.Null(initialSlot.QuerySelector("image"));
            Assert.Equal("О", initialSlot.QuerySelector(".ta-disc")!.TextContent.Trim());
        });
    }

    // #3740 — Абонементи. Renders ONLY when there is at least one active plan (spec → Required states,
    // the #3416 trap): a studio with none may sell at the desk, or not at all, and the page cannot tell
    // which, so an empty catalog renders no heading and no empty message — same silent-absence rule
    // Сторінки already follows.
    [Fact]
    public void NoActivePlans_RegionDoesNotRender()
    {
        var cut = RenderPage(plans: []);
        cut.WaitForAssertion(() => Assert.DoesNotContain("Memberships", cut.Markup));
    }

    // Control for the test above, in a SEPARATE render (bUnit refuses further service registration once a
    // component has been rendered once): "absent" cannot be explained by a client that renders nothing at
    // all, because a non-empty fixture on the identical path DOES show the heading.
    [Fact]
    public void NonEmptyPlans_RegionRenders()
    {
        var cut = RenderPage(plans: [Plan(Guid.NewGuid())]);
        cut.WaitForAssertion(() => Assert.Contains("Memberships", cut.Markup));
    }

    // #12443 — a rental accent has no «Абонементи» key (SpacePublicRent), so the section is the phone's only way to the plans and stays.
    [Fact]
    public void ARentalSpace_KeepsItsPlansUnderTheHero_BecauseItHasNoKeyForThem()
    {
        var cut = RenderPage(mode: OperatingMode.Rental, rental: RentalOf(), halls: [Hall("Світлий зал")], plans: [Plan(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".sh-phone a[href$='?sheet=plans']"));
            Assert.Single(cut.FindAll("#sh-plans a.pub-fd-row"));
        });
    }

    [Fact]
    public void Plans_RowShowsNameTermsAndPrice_AndLinksToTheBuyRoute()
    {
        var planId = Guid.NewGuid();
        var cut = RenderPage(plans: [Plan(planId, "8-visit pass", visitCount: 8, validityDays: 60, priceKopecks: 560000)]);

        cut.WaitForAssertion(() =>
        {
            var row = Assert.Single(cut.FindAll(".sh-shell .spl-row"));
            Assert.Contains("8-visit pass", row.TextContent);
            Assert.Equal($"/s/{Slug}/buy/{planId}", row.QuerySelector("a.spl-price")!.GetAttribute("href"));
            Assert.Contains("5\u00A0600", row.TextContent);
        });
    }

    // MembershipPlan.Create refuses a non-positive price and carries no free state (spec → Абонементи) —
    // there is no «Безкоштовно» branch to port from the class card, so an unlimited plan reads
    // «Unlimited», never a per-visit unit.
    [Fact]
    public void UnlimitedPlan_ReadsAsUnlimited_NotAVisitCount()
    {
        var cut = RenderPage(plans: [Plan(Guid.NewGuid(), "Unlimited pass", isUnlimited: true)]);

        cut.WaitForAssertion(() => Assert.Contains("Unlimited", cut.Markup));
    }

    // #3745 — same gate the schedule rows already obey: while the space is not yet open, a plan's
    // validity window would start on the wrong day (anchored to payment day), so the row stays
    // informational — no «Придбати», not a link into /buy/{PlanId}.
    [Fact]
    public void Gated_PlanRowStaysInformational_NoBuyLink()
    {
        var planId = Guid.NewGuid();
        var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: DateTimeOffset.UtcNow.AddDays(5), plans: [Plan(planId)]);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Абонемент 8", cut.Markup);
            Assert.Empty(cut.FindAll($"a[href='/s/{Slug}/buy/{planId}']"));
        });
    }

    // ── D36-S1 (board DeskSpacePublic) — the «Розклад» tab of the desktop frame ──

    // A row is «час · назва / хто · місця · ціна» and nothing the read does not carry: no hall, no waitlist.
    [Fact]
    public void DeskSchedule_RowSaysTimeTitleTeacherSeatsAndPrice()
    {
        var slot = Slot(Guid.NewGuid()) with { InstructorName = "Ірина Мельник", PriceKopecks = 30_000 };

        var cut = RenderPage(slots: [slot]);

        cut.WaitForAssertion(() =>
        {
            var row = cut.Find(".shd-row");
            Assert.Equal("Ранкова практика", row.QuerySelector(".shd-class")!.TextContent.Trim());
            Assert.Equal("Ірина Мельник", row.QuerySelector(".shd-who")!.TextContent.Trim());
            Assert.Equal("4 spots", row.QuerySelector(".shd-seats")!.TextContent.Trim());
            Assert.Equal("300\u00A0₴", row.QuerySelector(".shd-chip")!.TextContent.Trim());
        });
    }

    // Three prices of the read: none (an ask), zero (free), an amount. «Записатися» is the unpriced chip, as on the phone's sheet.
    [Theory]
    [InlineData(null, "Book")]
    [InlineData(0L, "free")]
    public void DeskSchedule_TheChipSaysBookForAnUnpricedClass_AndFreeForAFreeOne(long? kopecks, string chip)
    {
        var cut = RenderPage(slots: [Slot(Guid.NewGuid()) with { PriceKopecks = kopecks }]);

        cut.WaitForAssertion(() => Assert.Equal(chip, cut.Find(".shd-chip").TextContent.Trim()));
    }

    [Fact]
    public void DeskSchedule_ARowWithoutATeacherNameStaysSilentOnThatLine()
    {
        var cut = RenderPage(slots: [Slot(Guid.NewGuid()) with { InstructorName = "Ірина Мельник" }, Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".shd-who"));
            // Control: both rows rendered.
            Assert.Equal(2, cut.FindAll(".shd-row").Count);
        });
    }

    [Fact]
    public void DeskSchedule_TheStripIsSevenDaysFromToday_AndTheChosenDayIsTheOnlyOneListed()
    {
        var chosen = StudioClock.Today.AddDays(2);
        var cut = RenderPage(
            navigateTo: $"/s/{Slug}?day={StudioScheduleDays.Iso(chosen)}",
            slots: [SlotOnStudioDay(StudioClock.Today, 9, "Сьогоднішнє"), SlotOnStudioDay(chosen, 18, "Післязавтрашнє")]);

        cut.WaitForAssertion(() => Assert.Equal(7, cut.FindAll(".shd-day").Count));
        Assert.Equal("date", Assert.Single(cut.FindAll(".shd-day--on")).GetAttribute("aria-current"));
        var listed = cut.Find(".shd-list").TextContent;
        Assert.Contains("Післязавтрашнє", listed);
        Assert.DoesNotContain("Сьогоднішнє", listed);
    }

    [Fact]
    public void DeskSchedule_ADayWithNoClasses_SaysSo()
    {
        var cut = RenderPage(
            navigateTo: $"/s/{Slug}?day={StudioScheduleDays.Iso(StudioClock.Today.AddDays(5))}",
            slots: [SlotOnStudioDay(StudioClock.Today.AddDays(1), 9, "Є")]);

        cut.WaitForAssertion(() => Assert.Equal("No classes on this day", cut.Find(".shd-empty").TextContent.Trim()));
    }

    // ── D36-S1 — the frame: the head, and the tabs of the BUILT sections only ──

    [Fact]
    public void DeskFrame_HeadCarriesTheKindTheCityTheNameAndTheStreet()
    {
        var cut = RenderPage(slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Demo Studio", cut.Find(".pub-desk-name").TextContent.Trim());
            Assert.Equal("Studio · Київ", cut.Find(".pub-desk-eyebrow").TextContent.Replace("\u00A0", " ").Trim());
            Assert.StartsWith("вул. Прикладна, 1, Київ. ", cut.Find(".pub-desk-sub").TextContent.Trim(), StringComparison.Ordinal);
        });
    }

    // D52-V1 (#10025) — one sentence under the h1, the same words on the phone head and the desktop head, with the week's count in it.
    [Fact]
    public void TheFactSentence_StandsUnderTheName_OnThePhoneAndOnTheDesktop_WithTheSameWords()
    {
        var cut = RenderPage(slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var phone = cut.Find(".pub-hero-meta").TextContent.Trim();
            var desk = cut.Find(".pub-desk-sub").TextContent.Trim();
            Assert.Equal(phone, desk);
            Assert.StartsWith("вул. Прикладна, 1, Київ. ", phone, StringComparison.Ordinal);
            Assert.Contains("1 ", phone, StringComparison.Ordinal);
        });
    }

    // #13794 — a space with a city, no street and no classes: the line under the name does not repeat the eyebrow's city.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnderTheName_WithOnlyTheCity_StandWhatIsTaught_OrNoLine(bool declaresDisciplines)
    {
        var business = new FlowOS.Web.SEO.StudioBusinessFacts(null, null, null, [], IsSportsActivityLocation: false,
            Disciplines: declaresDisciplines ? ["Hatha", "Pilates"] : []);

        var cut = RenderPage(street: null, business: business);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Demo Studio", cut.Find(".pub-desk-name").TextContent.Trim());
            var lines = cut.FindAll(".pub-hero-meta, .pub-desk-sub").Select(e => e.TextContent.Trim()).ToList();
            if (declaresDisciplines)
                Assert.Equal(["Hatha · Pilates", "Hatha · Pilates"], lines);
            else
                Assert.Empty(lines);
        });
    }

    [Fact]
    public void DeskFrame_ASpaceWithNothingElse_HasOnlyTheScheduleTab()
    {
        var cut = RenderPage(slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var tab = Assert.Single(cut.FindAll(".pub-desk-tab"));
            Assert.Equal($"/s/{Slug}?tab=sched", tab.GetAttribute("href"));
            Assert.Equal("page", tab.GetAttribute("aria-current"));
            Assert.False(tab.TextContent.Any(char.IsDigit), "the tab carries no count (owner 19.11, #10975)");
            Assert.NotEmpty(tab.TextContent.Trim());
        });
    }

    [Fact]
    public void DeskFrame_TabsAreOnlyOfBuiltSections_InTheBoardsOrder()
    {
        var teacher = new StudioPublicTeacher(Guid.NewGuid(), "Марія Бондар", null, null, "mariia-bondar");
        var cut = RenderPage(about: "Простір для практики.", plans: [Plan(Guid.NewGuid())], teachers: [teacher], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var tabs = cut.FindAll(".pub-desk-tab");
            Assert.Equal(["about", "sched", "plans", "teachers"], tabs.Select(t => t.GetAttribute("href")!.Split("tab=")[1]));
            // Control: the pages tab is absent because there are no pages, not because a tab can never be absent.
            Assert.Empty(cut.FindAll(".pub-desk-tab[href$='tab=pages']"));
        });
    }

    [Fact]
    public void DeskFrame_TheRequestedTabOpens()
    {
        var planId = Guid.NewGuid();
        var cut = RenderPage(navigateTo: $"/s/{Slug}?tab=plans", plans: [Plan(planId)], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("page", cut.Find(".pub-desk-tab[href$='tab=plans']").GetAttribute("aria-current"));
            Assert.NotEmpty(cut.FindAll($".pub-desk-panel a[href='/s/{Slug}/buy/{planId}']"));
            Assert.Empty(cut.FindAll(".shd-days"));
        });
    }

    // #13725 — a link shared from a phone names a sheet; on a wide screen the tab of the same name opens, and a tab in the address wins over it.
    [Theory]
    [InlineData("?sheet=plans", "plans")]
    [InlineData("?tab=sched&sheet=plans", "sched")]
    public void DeskFrame_ASheetLinkOpensTheTabOfItsName(string query, string tab)
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}{query}", plans: [Plan(Guid.NewGuid())], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Equal("page", cut.Find($".pub-desk-tab[href$='tab={tab}']").GetAttribute("aria-current")));
    }

    // A link to a section this studio does not have lands on the front door, not on an empty panel.
    [Fact]
    public void DeskFrame_AnUnknownTabFallsBackToTheSchedule()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?tab=teachers", plans: [Plan(Guid.NewGuid())], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("page", cut.Find(".pub-desk-tab[href$='tab=sched']").GetAttribute("aria-current"));
            Assert.NotEmpty(cut.FindAll(".shd-days"));
        });
    }

    // «Про простір» holds what the place says about itself.
    [Fact]
    public void DeskFrame_TheAboutTab_CarriesTheText()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?tab=about", about: "Простір для практики.", slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Equal("Простір для практики.", cut.Find(".pub-desk-panel .sh-about").TextContent.Trim()));
    }

    // The control of the test above: a space that says nothing has no such tab.
    [Fact]
    public void DeskFrame_ASpaceThatSaysNothingAboutItself_HasNoAboutTab()
    {
        var cut = RenderPage(slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-desk-tab")));
        Assert.Empty(cut.FindAll(".pub-desk-tab[href$='tab=about']"));
    }

    // ── #4903 / relocated to list level by #5594 (owner ruling 2026-09-14): the trial-offer mark ──

    [Fact]
    public void PolicyEnabled_ShowsOneTrialLineAboveTheSchedule_NotOnEachRow()
    {
        var cut = RenderPage(
            trial: new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null),
            slots: [Slot(Guid.NewGuid()), Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shd-note")));
        Assert.Contains("First class free", cut.Markup);
        Assert.Equal(2, cut.FindAll(".shd-row").Count);
    }

    [Fact]
    public void DiscountedPolicyEnabled_TrialLineCarriesThePrice()
    {
        var cut = RenderPage(
            trial: new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks: 20_000),
            slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shd-note")));
        // #5594 — the amount, previously never shown anywhere on this mark.
        Assert.Contains("First class — 200\u00A0₴", cut.Markup);
    }

    [Fact]
    public void PolicyDisabled_ShowsNoTrialLine()
    {
        var cut = RenderPage(trial: TrialClassPolicyResult.Disabled, slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shd-row")));
        Assert.Empty(cut.FindAll(".shd-note"));
    }

    // Gated rows lose the booking affordance but stay informational — the trial line is informational
    // too, so it survives the gate (canon § Розклад addendum).
    [Fact]
    public void GatedSchedule_StillShowsTheTrialLine()
    {
        var cut = RenderPage(
            isBookingOpen: false, bookingOpensAtUtc: DateTimeOffset.UtcNow.AddDays(5),
            trial: new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks: 20_000),
            slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shd-row")));
        Assert.Contains("First class — 200\u00A0₴", cut.Markup);
    }

    // No schedule to attach the line to — the same absence rule ScheduleEmpty already follows for
    // every other row region (canon § Розклад addendum: "gated on there being a list to sit above").
    [Fact]
    public void NoUpcomingSlots_ShowsNoTrialLine_EvenWithPolicyEnabled()
    {
        var cut = RenderPage(
            trial: new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null),
            slots: []);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".shd-days")));
        Assert.Empty(cut.FindAll(".shd-note"));
    }

    // ── D52-X75 (boards SpacePublic, SpaceAbout) — nothing under the hero on the phone: the about text is clipped on the hero and opens in
    // its own sheet, the gallery is flipped on the hero, the conditions are behind their key only ──

    private const string AboutText = "Простір для щоденної практики на Подолі.";

    [Fact]
    public void AboutText_IsOnTheHero_AndItsLinkLeadsToTheSheetWithTheText()
    {
        var cut = RenderPage(about: AboutText, slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(AboutText, cut.Find(".sh-phone .pub-hero-about").TextContent.Trim());
            var more = cut.Find(".sh-phone a.pub-hero-about-more");
            Assert.Equal($"/s/{Slug}?sheet=about", more.GetAttribute("href"));
            Assert.Equal("More ›", more.TextContent.Trim());
            var sheet = cut.Find(".shs-layer[data-sheet='about'][data-open='false'][inert]");
            Assert.Equal(AboutText, sheet.QuerySelector(".sab-text")!.TextContent.Trim());
            // No second copy under the hero.
            Assert.Empty(cut.FindAll(".sh-shell .sh-about"));
            Assert.Single(cut.FindAll(".sh-shell.sh-shell--bare"));
        });
    }

    [Fact]
    public void AboutSheet_OpensOnTheQueryParameter()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=about", about: AboutText);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shs-layer[data-sheet='about'][data-open='true']")));
    }

    // Blank-but-present is the same state as unset: a DTO can carry whitespace from a construction site that did not go through the domain.
    [Theory]
    [InlineData(null)]
    [InlineData("   \n  ")]
    public void NoAboutText_DrawsNothingForIt(string? about)
    {
        var cut = RenderPage(about: about, slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            // Control: the hero did render.
            Assert.Single(cut.FindAll(".sh-phone .pub-hero-screen"));
            Assert.Empty(cut.FindAll(".pub-hero-about, .pub-hero-about-more, .pub-hero-screen--about"));
            Assert.Empty(cut.FindAll(".shs-layer[data-sheet='about']"));
        });
    }

    [Fact]
    public void GalleryImages_AreFlippedOnTheHero_NotDrawnUnderIt()
    {
        var cut = RenderPage(galleryImages: ["/media/hall-1.jpg", "/media/hall-2.jpg"], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-phone .pub-hero-dot").Count));
        Assert.Empty(cut.FindAll(".sh-shell .sh-gallery-wrap, .sh-shell .gallery"));
        Assert.StartsWith("/media/hall-1.jpg", cut.Find(".sh-phone img.pub-hero-photo").GetAttribute("src"));

        Swipe(cut, -120, 10);
        Assert.StartsWith("/media/hall-2.jpg", cut.Find(".sh-phone img.pub-hero-photo").GetAttribute("src"));
        // The last photo is the end: another swipe forward stays on it.
        Swipe(cut, -120, 10);
        Assert.StartsWith("/media/hall-2.jpg", cut.Find(".sh-phone img.pub-hero-photo").GetAttribute("src"));
        Swipe(cut, 120, 0);
        Assert.StartsWith("/media/hall-1.jpg", cut.Find(".sh-phone img.pub-hero-photo").GetAttribute("src"));
    }

    // A tap and a vertical scroll are not a swipe.
    [Theory]
    [InlineData(-20, 0)]
    [InlineData(-60, 200)]
    public void ATouchThatIsNotAHorizontalSwipe_KeepsThePhoto(double dx, double dy)
    {
        var cut = RenderPage(galleryImages: ["/media/hall-1.jpg", "/media/hall-2.jpg"]);
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sh-phone .pub-hero-dot").Count));

        Swipe(cut, dx, dy);

        Assert.StartsWith("/media/hall-1.jpg", cut.Find(".sh-phone img.pub-hero-photo").GetAttribute("src"));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void TheHeroListensForTouches_OnlyWhenThereIsAPhotoToFlipTo(int photos, bool listens)
    {
        var cut = RenderPage(galleryImages: [.. Enumerable.Range(1, photos).Select(i => $"/media/hall-{i}.jpg")]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-phone img.pub-hero-photo")));
        var hero = cut.Find(".sh-phone .pub-hero-screen");
        Assert.Equal(listens, hero.Attributes.Any(a => a.Name.Contains("ontouchstart", StringComparison.Ordinal)));
    }

    private static void Swipe(IRenderedComponent<StudioPublicHomePage> cut, double dx, double dy)
    {
        cut.Find(".sh-phone .pub-hero-screen").TouchStart(new TouchEventArgs { Touches = [new TouchPoint { ClientX = 200, ClientY = 300 }] });
        cut.Find(".sh-phone .pub-hero-screen").TouchEnd(new TouchEventArgs { ChangedTouches = [new TouchPoint { ClientX = 200 + dx, ClientY = 300 + dy }] });
    }

    // ── #6926 — the map and the phone, in the desktop frame's «Про простір» tab ──

    // D52-P8 (#7444): the address row of «Про простір» carries the space's «Уточнення» after the address, via « · »; the map link is the studio's own and does not change.
    [Fact]
    public void TheAddressRow_CarriesTheClarificationAfterTheAddress()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?tab=about", mapUrl: "https://maps.example/studio", addressNote: "2 поверх", slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var row = cut.FindAll(".pub-desk-panel .sh-contacts a.sh-contact").First();
            Assert.Equal("вул. Прикладна, 1, Київ · 2 поверх", row.QuerySelector(".sh-contact-value")!.TextContent);
            Assert.Equal("https://maps.example/studio", row.GetAttribute("href"));
        });
    }

    // #9879 (D52-K14 B6, board DeskSpacePublicAbout) — the contacts are ONE group of rows, in the order address · phone · networks, instead of two groups of keys that wrapped «2 + 1»:
    // each row carries a label, a value and one action, and a row is a link.
    [Fact]
    public void TheContacts_AreOneGroupOfRows_AddressPhoneThenNetworks_InTheAboutTab()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?tab=about", telephone: "+380671857885", mapUrl: "https://maps.example/studio",
            socials: [new StudioPublicSocialLink("Instagram", "https://www.instagram.com/prostir/"), new StudioPublicSocialLink("Telegram", "https://t.me/prostir_dykhannia")],
            slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var group = Assert.Single(cut.FindAll(".pub-desk-panel .sh-contacts"));
            var rows = group.QuerySelectorAll("a.sh-contact").ToList();
            Assert.Equal(4, rows.Count);

            Assert.Equal("https://maps.example/studio", rows[0].GetAttribute("href"));
            Assert.Equal("вул. Прикладна, 1, Київ", rows[0].QuerySelector(".sh-contact-value")!.TextContent);
            Assert.Equal("tel:+380671857885", rows[1].GetAttribute("href"));
            Assert.Equal("+380671857885", rows[1].QuerySelector(".sh-contact-value")!.TextContent);
            Assert.Equal("https://www.instagram.com/prostir/", rows[2].GetAttribute("href"));
            Assert.Equal("instagram.com/prostir", rows[2].QuerySelector(".sh-contact-value")!.TextContent);
            Assert.Equal("t.me/prostir_dykhannia", rows[3].QuerySelector(".sh-contact-value")!.TextContent);
            Assert.All(rows, row => Assert.NotEmpty(row.QuerySelector(".sh-contact-go")!.TextContent));
        });
    }

    [Fact]
    public void WithNothingToContact_ThereIsNoGroup_AndNoAboutTab()
    {
        var cut = RenderPage(slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-desk-tab")));
        Assert.Empty(cut.FindAll(".sh-contacts, a.sh-map, a.sh-tel"));
        Assert.Empty(cut.FindAll(".pub-desk-tab[href$='tab=about']"));
    }

    // Only the networks, no map and no phone: the group still renders (the old «Про простір» tab had no tab at all when only networks existed).
    [Fact]
    public void OnlyNetworks_StillRenderTheGroup()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?tab=about", socials: [new StudioPublicSocialLink("Instagram", "https://instagram.com/prostir")], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".pub-desk-panel .sh-contacts a.sh-contact"));
            Assert.Empty(cut.FindAll(".sh-map, .sh-tel"));
        });
    }

    [Fact]
    public void NoUpcomingSlots_ShowsNoTrialNote_EvenWithAnOffer()
    {
        var cut = RenderPage(trial: new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".shd-days")));
        Assert.Empty(cut.FindAll(".shd-note"));
    }

    // ── #7666 / D48-A6 — the «Умови» region ──

    private static StudioPublicConditions SomeConditions() => new(
    [
        new StudioPublicConditionGroup("safety", "Світло й безпека",
        [
            new StudioPublicConditionItem("power.generator", "Генератор", IsOwn: false, Hours: 6),
            new StudioPublicConditionItem("safety.shelter", "Укриття", IsOwn: false, ShelterWhere: "підвал", ShelterMinutes: 2),
        ], []),
        new StudioPublicConditionGroup("access", "Доступність",
            [new StudioPublicConditionItem("access.step_free", "Без сходинок", IsOwn: false)],
            ["Ліфт", "Доступний туалет"]),
        new StudioPublicConditionGroup("props", "Реквізит",
            [new StudioPublicConditionItem("Пледи для шавасани", "Пледи для шавасани", IsOwn: true)], []),
        new StudioPublicConditionGroup("own", "",
            [new StudioPublicConditionItem("Кіт Барсик", "Кіт Барсик", IsOwn: true)], []),
    ]);

    // D52-X75: the pills live in the desktop «Про простір» tab only; on the phone the conditions are behind their key.
    private static readonly string AboutTabHref = $"/s/{Slug}?tab=about";

    [Fact]
    public void ThePhonePage_DrawsNoConditionsUnderTheHero()
    {
        var cut = RenderPage(conditions: SomeConditions());

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".sh-phone a[href$='?sheet=cond']"));
            Assert.Empty(cut.FindAll(".sh-shell .sh-cond-pill"));
            Assert.Single(cut.FindAll(".sh-shell.sh-shell--bare"));
        });
    }

    [Fact]
    public void ShelterInsideTheBuilding_ZeroMinutes_ReadsAsInTheBuilding_NotAsZeroMinutes()
    {
        var conditions = new StudioPublicConditions(
        [
            new StudioPublicConditionGroup("safety", "Світло й безпека",
                [new StudioPublicConditionItem("safety.shelter", "Укриття", IsOwn: false, ShelterWhere: "підвал", ShelterMinutes: 0)], []),
        ]);

        var cut = RenderPage(navigateTo: AboutTabHref, conditions: conditions);

        cut.WaitForAssertion(() =>
        {
            var detail = cut.Find(".sh-cond-pill .sh-cond-detail").TextContent;
            Assert.True(detail.Contains("укриття в будівлі") || detail.Contains("shelter inside the building"), detail);
            Assert.DoesNotMatch(@"\b0\b", detail);
            Assert.Equal("підвал", cut.Find(".sh-cond-pill .sh-cond-where").TextContent.Trim());
        });
    }

    [Fact]
    public void Conditions_DeclaredByTheOwner_AreDrawnAsPillsInTheirGroups_WithDetailInThePill()
    {
        var cut = RenderPage(navigateTo: AboutTabHref, conditions: SomeConditions());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(4, cut.FindAll(".sh-cond-group").Count);
            Assert.Equal(5, cut.FindAll(".sh-cond-pill").Count);
            var generator = cut.FindAll(".sh-cond-pill").First(p => p.TextContent.Contains("Генератор"));
            Assert.Contains("6", generator.QuerySelector(".sh-cond-detail")!.TextContent);
            var shelter = cut.FindAll(".sh-cond-pill").First(p => p.TextContent.Contains("Укриття"));
            var shelterDetail = shelter.QuerySelector(".sh-cond-detail")!.TextContent;
            Assert.True(shelterDetail.Contains("до укриття 2 хв") || shelterDetail.Contains("to the shelter 2 min"), shelterDetail);
            Assert.Equal("підвал", shelter.QuerySelector(".sh-cond-where")!.TextContent.Trim());
        });
    }

    [Fact]
    public void Conditions_AccessibilityNamesWhatIsMissing_AndOnlyThere()
    {
        var cut = RenderPage(navigateTo: AboutTabHref, conditions: SomeConditions());

        cut.WaitForAssertion(() =>
        {
            var missing = cut.FindAll(".sh-cond-missing");
            Assert.Single(missing);
            Assert.Contains("Ліфт", missing[0].TextContent);
            Assert.Contains("Доступний туалет", missing[0].TextContent);
            Assert.DoesNotContain("Без сходинок", missing[0].TextContent);
        });
    }

    [Fact]
    public void Conditions_AnOwnAmenity_IsMarkedOwn_AndASystemOneIsNot()
    {
        var cut = RenderPage(navigateTo: AboutTabHref, conditions: SomeConditions());

        cut.WaitForAssertion(() =>
        {
            var own = cut.FindAll(".sh-cond-pill--own");
            Assert.Equal(2, own.Count);
            // In a catalogue group the pill carries the small «своє» label; in the «Своє» group the heading says it.
            var inProps = cut.FindAll(".sh-cond-pill").First(p => p.TextContent.Contains("Пледи"));
            Assert.NotNull(inProps.QuerySelector(".sh-cond-own"));
            var generator = cut.FindAll(".sh-cond-pill").First(p => p.TextContent.Contains("Генератор"));
            Assert.Null(generator.QuerySelector(".sh-cond-own"));
            Assert.DoesNotContain("sh-cond-pill--own", generator.ClassName);
        });
    }

    [Fact]
    public void Conditions_ANullDeclaration_DrawsNoRegionAtAll()
    {
        var cut = RenderPage(navigateTo: AboutTabHref, conditions: null);

        cut.WaitForAssertion(() =>
        {
            // Control: the page did render, so an absent region is a statement about this one.
            Assert.NotEmpty(cut.FindAll(".sh-phone .pub-hero-section"));
            Assert.Empty(cut.FindAll(".sh-cond-pill"));
        });
    }

    // ── #8390, owner 19.11 — the phone's first screen is the shared PublicHero, sections as one column of round keys (SpacePublicLong) ──

    [Fact]
    public void PhoneHero_DrawsTheSectionsAsAColumnOfKeys_EachOnlyWhenItsSectionExists_WithItsOwnGlyphAndNoCounter()
    {
        var cut = RenderPage(
            plans: [Plan(Guid.NewGuid())],
            teachers: [new StudioPublicTeacher(Guid.NewGuid(), "Марія Бондар", null, null, null)],
            slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var column = cut.Find(".pub-hero-id .pub-hero-sections--flow");
            Assert.Equal("more", column.GetAttribute("data-fold"));
            var keys = cut.FindAll(".pub-hero-section:not(.pub-hero-more)");
            Assert.Equal(["Schedule", "Memberships", "Teachers"], keys.Select(t => t.QuerySelector(".pub-hero-section-label")!.TextContent.Trim()));
            Assert.Equal($"/s/{Slug}?sheet=sched", keys[0].GetAttribute("href"));
            Assert.Equal($"/s/{Slug}?sheet=plans", keys[1].GetAttribute("href"));
            Assert.Equal($"/s/{Slug}?sheet=teachers", keys[2].GetAttribute("href"));
            // A key never jumps nowhere: «Абонементи» and «Викладачі» open their sheets — «Викладачі» even when the teacher has no public page (D52-X37).
            Assert.Single(cut.FindAll(".shs-layer[data-sheet='teachers']"));
            // One glyph per section, none repeated, and no number beside any of them.
            var glyphs = keys.Select(k => k.QuerySelector(".pub-hero-section-btn svg")!.OuterHtml).ToList();
            Assert.Equal(glyphs.Count, glyphs.Distinct().Count());
            Assert.All(keys, k => Assert.DoesNotContain(k.QuerySelector(".pub-hero-section-btn")!.TextContent, char.IsDigit));
        });
    }

    // SpacePublicShort — «Ще» is in the column from the start and hidden until hero-fold.js finds that the keys do not all fit; it opens the rest.
    [Fact]
    public void PhoneHero_HasAHiddenMoreKey_ForTheScript_AtTheEndOfTheColumn()
    {
        var cut = RenderPage(plans: [Plan(Guid.NewGuid())], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var more = cut.Find(".pub-hero-sections--flow .pub-hero-more");
            Assert.True(more.HasAttribute("hidden"));
            Assert.Equal("false", more.GetAttribute("aria-expanded"));
            Assert.Equal("More", more.QuerySelector(".pub-hero-section-label")!.TextContent.Trim());
            Assert.Equal("pub-hero-more", cut.FindAll(".pub-hero-sections--flow > *").Last().ClassList.Last());
        });
    }

    // Owner 19.11, D52-X36 (board SpacePages) — «Сторінки» is the last key of the column, and its sheet lists the published pages of the space
    // with the first line of each text. Each claim carries its control: a space with no page has neither the key nor the sheet.
    private static readonly StudioContentPageLink[] TwoPages =
    [
        new("Як підготуватися до першого заняття", "/pages/demo-studio/yak-pidhotuvatysia", "Що взяти, як дістатися і що буде на занятті"),
        new("Правила простору", "/pages/demo-studio/pravyla"),
    ];

    [Fact]
    public void PagesKey_IsTheLastKeyOfTheColumn_AndLeadsToTheSheet_WhenTheSpaceHasPages()
    {
        var cut = RenderPage(plans: [Plan(Guid.NewGuid())], pages: TwoPages, slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var keys = cut.FindAll(".pub-hero-section:not(.pub-hero-more)");
            var last = keys[^1];
            Assert.Equal($"/s/{Slug}?sheet=pages", last.GetAttribute("href"));
            Assert.Equal("Pages", last.QuerySelector(".pub-hero-section-label")!.TextContent.Trim());
            Assert.Equal(["Schedule", "Memberships", "Pages"], keys.Select(k => k.QuerySelector(".pub-hero-section-label")!.TextContent.Trim()));
        });
    }

    // #14026 (boards SpacePublicShop, DeskSpacePublicShop) — the door to the shop: a key of the phone's column and a tab of the frame, each before «Сторінки».
    [Fact]
    public void ASpaceWithGoods_LeadsToItsShop_FromTheKeyAndTheTab()
    {
        var cut = RenderPage(plans: [Plan(Guid.NewGuid())], pages: TwoPages, shop: true, slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var keys = cut.FindAll(".pub-hero-section:not(.pub-hero-more)");
            Assert.Equal(["Schedule", "Memberships", "Shop", "Pages"], keys.Select(k => k.QuerySelector(".pub-hero-section-label")!.TextContent.Trim()));
            Assert.Equal($"/s/{Slug}/shop", keys[^2].GetAttribute("href"));

            var tabs = cut.FindAll("a.pub-desk-tab");
            Assert.Equal(["Schedule", "Memberships", "Shop", "Pages"], tabs.Select(t => t.TextContent.Trim()));
            Assert.Equal($"/s/{Slug}/shop", tabs[^2].GetAttribute("href"));
            Assert.DoesNotContain("pub-desk-tab--on", tabs[^2].ClassList);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheShopDoor_StandsOnlyForASpaceWithGoods_AndIsLastWithoutPages(bool shop)
    {
        var cut = RenderPage(plans: [Plan(Guid.NewGuid())], shop: shop, slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll("a.pub-desk-tab"));
            var doors = cut.FindAll($"a[href='/s/{Slug}/shop']");
            Assert.Equal(shop ? 2 : 0, doors.Count);
            if (shop)
                Assert.Equal($"/s/{Slug}/shop", cut.FindAll("a.pub-desk-tab")[^1].GetAttribute("href"));
        });
    }

    [Fact]
    public void PagesSheet_ListsEachPageWithItsFirstLine_AndOpensOnItsQuery()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=pages", pages: TwoPages, slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("true", cut.Find(".shs-layer[data-sheet='pages']").GetAttribute("data-open"));
            var rows = cut.FindAll("a.stp-row");
            Assert.Equal(["/pages/demo-studio/yak-pidhotuvatysia", "/pages/demo-studio/pravyla"], rows.Select(r => r.GetAttribute("href")));
            Assert.Equal("Як підготуватися до першого заняття", rows[0].QuerySelector(".stp-title")!.TextContent.Trim());
            Assert.Equal("Що взяти, як дістатися і що буде на занятті", rows[0].QuerySelector(".stp-excerpt")!.TextContent.Trim());
            // The control: a page with no text shows its title alone — no empty line, no placeholder.
            Assert.Null(rows[1].QuerySelector(".stp-excerpt"));
            Assert.Equal("Правила простору", rows[1].QuerySelector(".stp-title")!.TextContent.Trim());
        });
    }

    [Fact]
    public void PagesSheet_IsClosedWithoutItsQuery_ButStillInThePage()
    {
        var cut = RenderPage(pages: TwoPages, slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.NotEqual("true", cut.Find(".shs-layer[data-sheet='pages']").GetAttribute("data-open")));
    }

    [Fact]
    public void ASpaceWithNoPages_HasNoPagesKeyAndNoPagesSheet()
    {
        var cut = RenderPage(plans: [Plan(Guid.NewGuid())], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-hero-section:not(.pub-hero-more)")));
        Assert.DoesNotContain(cut.FindAll(".pub-hero-section:not(.pub-hero-more)"), k => k.GetAttribute("href")!.EndsWith("sheet=pages", StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".shs-layer[data-sheet='pages']"));
    }

    [Fact]
    public void DeskPagesTab_RowsCarryTheFirstLineToo()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?tab=pages", pages: TwoPages, slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll(".pub-desk-panel a.sh-page");
            Assert.Equal(2, rows.Count);
            Assert.Equal("Що взяти, як дістатися і що буде на занятті", rows[0].QuerySelector(".sh-page-excerpt")!.TextContent.Trim());
            Assert.Null(rows[1].QuerySelector(".sh-page-excerpt"));
        });
    }

    // #8390 — the «Викладачі» sheet (board SpaceTeachers) opens on `?sheet=teachers` and lists every teacher of the space; the one
    // with a public page leads to it (the control of the test after this one, where nobody has a page).
    [Fact]
    public void TeachersSheet_OpensOnItsQuery_AndItsTileLeadsThere()
    {
        var teacher = new StudioPublicTeacher(Guid.NewGuid(), "Марія Бондар", null, null, "mariia-bondar");
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=teachers", teachers: [teacher], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("/p/mariia-bondar", Assert.Single(cut.FindAll(".shs-layer[data-sheet='teachers'] a.stt-row")).GetAttribute("href"));
            Assert.Equal("true", cut.Find(".shs-layer[data-sheet='teachers']").GetAttribute("data-open"));
            Assert.Equal($"/s/{Slug}?sheet=teachers", cut.Find(".pub-hero-section:not(.pub-hero-more)[href$='sheet=teachers']").GetAttribute("href"));
        });
    }

    // Owner 25.11, D52-X37 — nobody has a public page, and the sheet still opens and still lists everyone: the same row, not a link.
    [Fact]
    public void TeachersSheet_WhenNoTeacherHasAPage_StillOpens_AndListsThemWithoutALink()
    {
        var cut = RenderPage(
            navigateTo: $"/s/{Slug}?sheet=teachers",
            teachers: [new StudioPublicTeacher(Guid.NewGuid(), "Без сторінки", null, null, null)],
            slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("true", cut.Find(".shs-layer[data-sheet='teachers']").GetAttribute("data-open"));
            Assert.Empty(cut.FindAll(".shs-layer[data-sheet='teachers'] a.stt-row"));
            Assert.Equal("Без сторінки", Assert.Single(cut.FindAll(".shs-layer[data-sheet='teachers'] span.stt-row--plain .stt-name")).TextContent);
        });
    }

    // The 1440 tabs draw the rows of the sheets (DeskSpacePublicTeachers, DeskSpacePublicPlans); the tab «Викладачі» is not empty
    // when nobody has a page, and the plan's price is the pill that buys — there is no «Придбати» (control: the sheets keep the same rows).
    [Fact]
    public void DeskTeachersTab_DrawsTheSheetsRows_AtTheDeskSize_EvenWhenNobodyHasAPage()
    {
        var cut = RenderPage(
            navigateTo: $"/s/{Slug}?tab=teachers",
            teachers: [new StudioPublicTeacher(Guid.NewGuid(), "З сторінкою", null, null, "z-storinkoiu"), new StudioPublicTeacher(Guid.NewGuid(), "Без сторінки", null, null, null)],
            slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var list = cut.Find(".pub-desk-panel .stt-list--desk");
            Assert.Equal(["З сторінкою", "Без сторінки"], list.QuerySelectorAll(".stt-name").Select(n => n.TextContent));
            Assert.Single(list.QuerySelectorAll("a.stt-row"));
            Assert.Single(list.QuerySelectorAll("span.stt-row--plain"));
        });
    }

    [Fact]
    public void DeskPlansTab_RowsHaveThePricePill_NotABuyLink()
    {
        var planId = Guid.NewGuid();
        var cut = RenderPage(navigateTo: $"/s/{Slug}?tab=plans", plans: [Plan(planId)], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var row = Assert.Single(cut.FindAll(".pub-desk-panel .spl-list--desk .spl-row"));
            Assert.Equal($"/s/{Slug}/buy/{planId}", row.QuerySelector("a.spl-price")!.GetAttribute("href"));
            Assert.DoesNotContain("sh-plan-buy", cut.Find(".pub-desk-panel").InnerHtml);
        });
    }

    // The control for the test above: a space with no plans, no teachers and no conditions shows only «Розклад» —
    // a tile that leads nowhere is worse than none.
    [Fact]
    public void PhoneHero_ASpaceWithNothingElse_ShowsOnlyTheScheduleTile()
    {
        var cut = RenderPage(slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var key = Assert.Single(cut.FindAll(".pub-hero-section:not(.pub-hero-more)"));
            Assert.False(key.TextContent.Any(char.IsDigit), "the key carries no count (owner 19.11, #10975)");
        });
    }

    [Fact]
    public void PhoneHero_BookPill_OpensTheScheduleSheet_AndNamesTheNearestClass()
    {
        var cut = RenderPage(slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var pill = cut.Find("a.pub-hero-book");
            Assert.Equal($"/s/{Slug}?sheet=sched", pill.GetAttribute("href"));
            Assert.Equal("Book", pill.QuerySelector(".pub-hero-book-title")!.TextContent.Trim());
            Assert.Contains("next", pill.QuerySelector(".pub-hero-book-when")!.TextContent);
        });
    }

    [Fact]
    public void PhoneHero_BeforeBookingOpens_ThePillIsALook_AndPromisesNoClass()
    {
        var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: DateTimeOffset.UtcNow.AddDays(5), slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var pill = cut.Find("a.pub-hero-book");
            Assert.Equal("View schedule", pill.QuerySelector(".pub-hero-book-title")!.TextContent.Trim());
            Assert.Equal("", pill.QuerySelector(".pub-hero-book-when")!.TextContent.Trim());
        });
    }

    // The control for the test below: without `?sheet=sched` the page renders and no sheet does.
    [Fact]
    public void ScheduleSheet_IsNotThereWithoutTheQueryParameter()
    {
        var cut = RenderPage(slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-shell")));
        // #8471 — the sheet is in the page, closed and inert, so the script can open it in place.
        Assert.Single(cut.FindAll(".shs-layer[data-sheet='sched'][data-open='false'][inert]"));
        Assert.Empty(cut.FindAll(".shs-layer[data-open='true']"));
    }

    [Fact]
    public void ScheduleSheet_OpensOnTheQueryParameter()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=sched", slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shs-layer[data-sheet='sched'][data-open='true']")));
        Assert.Empty(cut.FindAll(".shs-layer[data-sheet='sched'][inert]"));
    }

    // #8390 — the «Абонементи» sheet (board SpacePlans) opens on `?sheet=plans`, and only for a space that has plans. The control
    // for the test below: without the parameter the page renders and no sheet does.
    [Fact]
    public void PlansSheet_IsNotThereWithoutTheQueryParameter()
    {
        var cut = RenderPage(plans: [Plan(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-shell")));
        Assert.Single(cut.FindAll(".shs-layer[data-sheet='plans'][data-open='false'][inert]"));
        Assert.Empty(cut.FindAll(".shs-layer[data-open='true']"));
    }

    [Fact]
    public void PlansSheet_OpensOnTheQueryParameter()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=plans", plans: [Plan(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shs-layer[data-sheet='plans'][data-open='true']")));
    }

    [Fact]
    public void PlansSheet_IsNotThereForASpaceWithNoPlans()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=plans", slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-shell")));
        // Control: the schedule sheet of the same page IS there, so "no plans sheet" is not a page that rendered no sheets.
        Assert.Single(cut.FindAll(".shs-layer[data-sheet='sched']"));
        Assert.Empty(cut.FindAll(".shs-layer[data-sheet='plans']"));
    }

    // #8485 — the «Зали в оренду» sheet (board SpaceHalls) opens on `?sheet=halls`, only for a space that offers a hall, and its tile
    // leads to it. The controls: without a hall there is neither a tile nor a sheet while the schedule sheet of the same page is there.
    private static StudioPublicHall Hall(string name, ConfirmationMode mode = ConfirmationMode.Manual, int freeCancelHours = 24, string? photo = null) =>
        new(Guid.NewGuid(), name, 14, 30_000, 40_000, mode, freeCancelHours, photo);

    [Fact]
    public void HallsSheet_IsNotThereForASpaceThatOffersNoHall()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=halls", slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-shell")));
        Assert.Single(cut.FindAll(".shs-layer[data-sheet='sched']"));
        Assert.Empty(cut.FindAll(".shs-layer[data-sheet='halls']"));
        Assert.DoesNotContain(cut.FindAll(".pub-hero-section:not(.pub-hero-more)"), t => t.GetAttribute("href")!.EndsWith("sheet=halls", StringComparison.Ordinal));
    }

    [Fact]
    public void HallsSheet_OpensOnTheQueryParameter_AndTheTileLeadsToIt()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=halls", halls: [Hall("Світлий зал")], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shs-layer[data-sheet='halls'][data-open='true']")));
        Assert.Contains(cut.FindAll(".pub-hero-section:not(.pub-hero-more)"), t => t.GetAttribute("href") == $"/s/{Slug}?sheet=halls");
    }

    [Fact]
    public void HallsSheet_RowSaysNameSeatsEveningAndHourPrice_AndTheHourPriceLeadsToRenting()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=halls", halls: [Hall("Світлий зал")]);

        cut.WaitForAssertion(() =>
        {
            var row = Assert.Single(cut.FindAll(".shh-row"));
            Assert.Equal("Світлий зал", row.QuerySelector(".shh-name")!.TextContent.Trim());
            Assert.Equal("14 seats · evening 400 ₴", row.QuerySelector(".shh-sub")!.TextContent.Trim());
            var price = row.QuerySelector(".shh-price")!;
            Assert.Equal("300 ₴/h", price.TextContent.Trim());
            Assert.Equal("/practitioner/find-hall", price.GetAttribute("href"));
        });
    }

    [Fact]
    public void HallsSheet_PhotoIsTheHallsOwn_AndAHallWithoutOneDrawsTheEmptySwatch()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=halls", halls: [Hall("Світлий зал", photo: "/media/a.jpg"), Hall("Камерний зал")]);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("/media/a.jpg", Assert.Single(cut.FindAll("img.shh-photo")).GetAttribute("src"));
            Assert.Single(cut.FindAll("span.shh-photo--none"));
        });
    }

    [Fact]
    public void HallsSheet_SaysBesideTheSpaceNameThatThePlatformTakesNoCommission_AndTheOtherSheetsDoNot()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=halls", halls: [Hall("Світлий зал")], plans: [Plan(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("no platform commission", cut.Find(".shs-layer[data-sheet='halls'] .shs-space").TextContent);
            // Control: the plans sheet of the same page shows the space name without it.
            Assert.DoesNotContain("commission", cut.Find(".shs-layer[data-sheet='plans'] .shs-space").TextContent);
        });
    }

    [Fact]
    public void HallsSheet_TermsAreStatedOnceWhenEveryHallSaysTheSame()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=halls", halls: [Hall("Світлий зал"), Hall("Камерний зал")]);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["by the host", "24 h ahead"], cut.FindAll(".shh-term-value").Select(v => v.TextContent.Trim()));
            Assert.Equal(["Confirmation", "Free cancellation"], cut.FindAll(".shh-term-name").Select(v => v.TextContent.Trim()));
        });
    }

    [Fact]
    public void HallsSheet_ATermTheHallsDisagreeOnIsNotStated()
    {
        var differing = RenderPage(navigateTo: $"/s/{Slug}?sheet=halls", halls: [Hall("Світлий зал"), Hall("Камерний зал", ConfirmationMode.Auto, freeCancelHours: 24)]);

        differing.WaitForAssertion(() =>
        {
            Assert.Equal(2, differing.FindAll(".shh-row").Count);
            Assert.Equal(["24 h ahead"], differing.FindAll(".shh-term-value").Select(v => v.TextContent.Trim()));
        });
    }

    [Fact]
    public void HallsSheet_AnAutoModeSaysAutomatic_AndNoCancellationWindowStatesNoLine()
    {
        var auto = RenderPage(navigateTo: $"/s/{Slug}?sheet=halls", halls: [Hall("Світлий зал", ConfirmationMode.Auto, freeCancelHours: 0)]);
        auto.WaitForAssertion(() => Assert.Equal(["automatic"], auto.FindAll(".shh-term-value").Select(v => v.TextContent.Trim())));
    }

    // #8390 — the «Умови» sheet (board SpaceCond) opens on `?sheet=cond`, and only for a space that declared conditions; the
    // «Умови» tile opens it instead of jumping to the section below.
    [Fact]
    public void ConditionsSheet_OpensOnTheQueryParameter_AndTheTileLeadsToIt()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=cond", conditions: SomeConditions());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shs-layer[data-sheet='cond'][data-open='true']")));
        Assert.Equal($"/s/{Slug}?sheet=cond", cut.Find(".pub-hero-section:not(.pub-hero-more)[href$='sheet=cond']").GetAttribute("href"));
    }

    [Fact]
    public void ConditionsSheet_IsNotThereWithoutTheParameter()
    {
        var cut = RenderPage(conditions: SomeConditions());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-shell")));
        Assert.Single(cut.FindAll(".shs-layer[data-sheet='cond'][data-open='false'][inert]"));
        Assert.Empty(cut.FindAll(".shs-layer[data-open='true']"));
    }

    [Fact]
    public void ConditionsSheet_IsNotThereForASpaceWithNoConditions()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=cond", slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-shell")));
        Assert.Single(cut.FindAll(".shs-layer[data-sheet='sched']"));
        Assert.Empty(cut.FindAll(".shs-layer[data-sheet='cond']"));
    }


    // #7413, D19-S7 — the accent follows the operating mode. Every case carries its counterpart on the same page: the rental key and tiles
    // are not there for a space that runs its own schedule, and «Зали» is not there for it either although it has a hall.
    private static CatalogRental RentalOf(int freeHours = 6, long fromKopecks = 25_000) => new(2, 14, fromKopecks, freeHours, []);

    private static string[] TileLabels(IRenderedComponent<StudioPublicHomePage> cut) =>
        [.. cut.FindAll(".pub-hero-section:not(.pub-hero-more) .pub-hero-section-label").Select(l => l.TextContent.Trim())];

    [Fact]
    public void RentalMode_OpensOnFindFreeTime_WithWhatIsFreeTodayAndTheLowestHourPrice_AndLeadsToTheHalls()
    {
        var cut = RenderPage(mode: OperatingMode.Rental, rental: RentalOf(), halls: [Hall("Світлий зал")], plans: [Plan(Guid.NewGuid())], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sh-phone .pub-hero-book")));
        var key = cut.Find(".sh-phone .pub-hero-book");
        Assert.Equal("Find free time", key.QuerySelector(".pub-hero-book-title")!.TextContent.Trim());
        Assert.Equal($"6 h free today · from {PublicPriceDisplay.Format(25_000)}", key.QuerySelector(".pub-hero-book-when")!.TextContent.Trim());
        Assert.Equal($"/s/{Slug}?sheet=halls", key.GetAttribute("href"));
        Assert.DoesNotContain("Memberships", TileLabels(cut));
        Assert.Equal("Halls", TileLabels(cut)[0]);
    }

    [Fact]
    public void RentalMode_WithNothingFreeToday_SaysOnlyTheLowestHourPrice()
    {
        var cut = RenderPage(mode: OperatingMode.Rental, rental: RentalOf(freeHours: 0), halls: [Hall("Світлий зал")], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sh-phone .pub-hero-book")));
        Assert.Equal($"from {PublicPriceDisplay.Format(25_000)}", cut.Find(".sh-phone .pub-hero-book .pub-hero-book-when").TextContent.Trim());
    }

    [Fact]
    public void OwnScheduleMode_KeepsBook_AndDrawsNoHallsTile_EvenWithAHall()
    {
        var cut = RenderPage(mode: OperatingMode.OwnSchedule, halls: [Hall("Світлий зал")], plans: [Plan(Guid.NewGuid())], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sh-phone .pub-hero-book")));
        Assert.DoesNotContain("Find free time", cut.Find(".sh-phone .pub-hero-book").TextContent);
        Assert.Contains("Memberships", TileLabels(cut));
        Assert.DoesNotContain(cut.FindAll(".pub-hero-section:not(.pub-hero-more)"), t => t.GetAttribute("href")!.EndsWith("sheet=halls", StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".shs-layer[data-sheet='halls']"));
    }

    [Fact]
    public void BothMode_KeepsBook_AndAddsTheHallsTile()
    {
        var cut = RenderPage(mode: OperatingMode.Both, halls: [Hall("Світлий зал")], plans: [Plan(Guid.NewGuid())], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sh-phone .pub-hero-book")));
        Assert.DoesNotContain("Find free time", cut.Find(".sh-phone .pub-hero-book").TextContent);
        Assert.Contains(cut.FindAll(".pub-hero-section:not(.pub-hero-more)"), t => t.GetAttribute("href") == $"/s/{Slug}?sheet=halls");
        Assert.Contains("Memberships", TileLabels(cut));
    }

    private sealed class FakeStudioPublicHomeClient(
        AvailableSlotDto[] slots, StudioPublicTeacher[] teachers, MembershipPlanDto[] plans, bool isBookingOpen, DateTimeOffset? bookingOpensAtUtc,
        string? logoRef = null, TrialClassPolicyResult? trial = null, string? about = null, string[]? galleryImages = null,
        StudioPublicTeacher[]? rentingTeachers = null, string? telephone = null, string? mapUrl = null,
        StudioPublicConditions? conditions = null, StudioPublicHall[]? halls = null, StudioPublicSocialLink[]? socials = null, string? addressNote = null,
        FlowOS.Web.SEO.StudioBusinessFacts? business = null, OperatingMode mode = OperatingMode.Rental, CatalogRental? rental = null,
        string? street = "вул. Прикладна, 1", bool shop = false) : IStudioPublicHomeClient
    {
        public Task<StudioPublicHome?> GetAsync(string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<StudioPublicHome?>(new StudioPublicHome(
                "Demo Studio", tenantSlug, street, "Київ", telephone, mapUrl,
                slots, teachers, plans, isBookingOpen, bookingOpensAtUtc, logoRef, trial, about, galleryImages,
                RentingTeachers: rentingTeachers, Conditions: conditions, Halls: halls, SocialLinks: socials, AddressNote: addressNote, Business: business, OperatingMode: mode, Rental: rental, HasShop: shop));
    }

    // #12528 (board PublicProfilePlans, «the same section on /s»): the space's learning plans are their own key «Плани», beside «Абонементи» (which keeps
    // `sheet=plans`), read for THIS space's tenant; `?plan={slug}` opens the plan's sheet over the page.
    private sealed class HomeWithTenant(IStudioPublicHomeClient inner, Guid tenant) : IStudioPublicHomeClient
    {
        public async Task<StudioPublicHome?> GetAsync(string tenantSlug, CancellationToken cancellationToken) =>
            await inner.GetAsync(tenantSlug, cancellationToken) is { } home ? home with { TenantId = tenant } : null;

        public Task<PublicSpaceStatus?> GetSpaceStatusAsync(string tenantSlug, CancellationToken cancellationToken) => inner.GetSpaceStatusAsync(tenantSlug, cancellationToken);
    }

    private sealed class SpacePlans : FlowOS.Web.LearningPaths.IPlanStartClient
    {
        public List<FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner> Asked { get; } = [];

        public Task<IReadOnlyList<FlowOS.Web.LearningPaths.PublicPlanView>> GetPlansAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, CancellationToken cancellationToken)
        {
            Asked.Add(owner);
            return Task.FromResult<IReadOnlyList<FlowOS.Web.LearningPaths.PublicPlanView>>(
                [new(Guid.NewGuid(), "basics", "Vinyasa basics", FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathForm.Steps, "Vinyasa", null, 0, null, 0, [])]);
        }

        public Task<Guid> StartAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid planId, PlatformActorId student, CancellationToken cancellationToken) =>
            Task.FromResult(Guid.NewGuid());
    }

    [Fact]
    public void LearningPlansKey_StandsBesideMemberships_ReadsThisSpace_AndAPlanAddressOpensItsSheet()
    {
        var tenant = Guid.NewGuid();
        var plans = new SpacePlans();
        Services.AddSingleton<FlowOS.Web.LearningPaths.IPlanStartClient>(plans);
        Services.AddSingleton<IStudioPublicHomeClient>(new HomeWithTenant(
            new FakeStudioPublicHomeClient([], [], [Plan(Guid.NewGuid())], true, null, mode: OperatingMode.OwnSchedule), tenant));
        Services.AddSingleton<IPublicContentClient>(new FakePublicContentClient());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/s/{Slug}?plan=basics");

        var cut = Render<StudioPublicHomePage>(p => p.Add(c => c.Slug, Slug));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=public-plan-start]")));
        var hrefs = cut.FindAll("a.pub-hero-section").Select(a => a.GetAttribute("href")).ToList();
        Assert.Equal(hrefs.IndexOf($"/s/{Slug}?sheet=plans") + 1, hrefs.IndexOf($"/s/{Slug}?sheet=learning"));
        Assert.Equal(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner.Studio(new TenantId(tenant)), Assert.Single(plans.Asked.Distinct()));
    }

    private sealed class FakePublicContentClient(IReadOnlyList<StudioContentPageLink>? pages = null) : IPublicContentClient
    {
        public Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(
            string tenantSlug, string slug, CancellationToken cancellationToken) => Task.FromResult<PublicContentPageDto?>(null);

        public Task<IReadOnlyList<StudioContentPageLink>> ListPublishedPagesAsync(
            string tenantSlug, CancellationToken cancellationToken) => Task.FromResult(pages ?? []);
    }

    // ── #4086 — the studio mark ──
    //
    // This page's spec has required a mark in region 1 since #3629 and never had one: before this the
    // hero was text-only, with no <img> and no initial disc anywhere in the component. So each assertion
    // below carries its control — an "absent" claim must be able to fail, or a page that simply renders
    // nothing passes every negative in the file.

    [Fact]
    public void NoLogo_RendersTheGeneratedInitial_NotAnImage()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            // Control: the slot exists at all, so "no img" below is a statement about the slot's
            // CONTENTS and not about a hero that failed to render.
            Assert.Single(cut.FindAll(".pub-desk-mark"));
            // Two words, two initials — StudioInitials' existing rule, unchanged by #4086.
            Assert.Equal("DS", cut.Find(".pub-desk-mark").TextContent.Trim());
            Assert.Empty(cut.FindAll(".pub-desk-mark-img"));
        });
    }

    [Fact]
    public void Logo_RendersTheStudioMark_AtTheMediaRoute()
    {
        var cut = RenderPage(logoRef: "t.9f2c.a71b");

        cut.WaitForAssertion(() =>
        {
            var img = cut.Find(".pub-desk-mark-img");
            // The ref is an opaque key; the page owns composing the /media/ prefix.
            Assert.Equal("/media/t.9f2c.a71b", img.GetAttribute("src"));
            // The fallback must be GONE, not merely covered — control for the assertion above.
            Assert.Empty(cut.Find(".pub-desk-mark").TextContent.Trim());
        });
    }

    // Decorative by design: the studio's name directly below is the accessible identity, and a second
    // navigating affordance in the hero would compete with the CTA.
    [Fact]
    public void Mark_IsDecorative_AndNotALink()
    {
        var cut = RenderPage(logoRef: "t.9f2c.a71b");

        cut.WaitForAssertion(() =>
        {
            var mark = cut.Find(".pub-desk-mark");
            Assert.Equal("true", mark.GetAttribute("aria-hidden"));
            Assert.Empty(mark.QuerySelectorAll("a"));
            Assert.Equal(string.Empty, cut.Find(".pub-desk-mark-img").GetAttribute("alt"));
        });
    }
}
