using System.Globalization;
using System.Text.Json;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Components.Pages.Public;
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
        params AvailableSlotDto[] slots)
    {
        Services.AddSingleton<IStudioPublicHomeClient>(
            new FakeStudioPublicHomeClient(slots, teachers ?? [], plans ?? [], isBookingOpen, bookingOpensAtUtc, logoRef, trial, about, galleryImages, rentingTeachers, telephone, mapUrl, conditions, halls));
        Services.AddSingleton<IPublicContentClient>(new FakePublicContentClient());
        if (navigateTo is not null)
            Services.GetRequiredService<NavigationManager>().NavigateTo(navigateTo);
        return Render<StudioPublicHomePage>(p => p.Add(c => c.Slug, Slug));
    }

    // <HeadContent> reaches the markup only alongside a <HeadOutlet> (StudioClassesPageTests, #3963).
    private IRenderedComponent<IComponent> RenderPageWithHead(string? telephone = null, string? mapUrl = null)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IStudioPublicHomeClient>(
            new FakeStudioPublicHomeClient([], [], [], true, null, telephone: telephone, mapUrl: mapUrl));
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
            var doc = JsonDocument.Parse(script.TextContent).RootElement;
            if (doc.GetProperty("@type").GetString() == "LocalBusiness")
                return doc;
        }

        return null;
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

    private static AvailableSlotDto SlotWithSeats(Guid id, int available) =>
        new(id, "Ранкова практика", DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(3), 10, available);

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

    [Fact]
    public void Gated_CtaReadsAsAPreview_SameTarget()
    {
        var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: DateTimeOffset.UtcNow.AddDays(5));

        cut.WaitForAssertion(() =>
        {
            var cta = cut.Find("a.sh-cta");
            Assert.Equal($"/s/{Slug}/classes", cta.GetAttribute("href"));
            Assert.Equal("View schedule", cta.TextContent.Trim());
        });
    }

    [Fact]
    public void Gated_ShowsTheHonestOpensAtLine()
    {
        var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: DateTimeOffset.UtcNow.AddDays(5), slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-booking-opens-at")));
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
            Assert.Single(cut.FindAll(".sh-booking-opens-at"));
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
                var text = cut.Find(".sh-booking-opens-at").TextContent;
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
            var cta = cut.Find("a.sh-cta");
            Assert.Equal("Book a class", cta.TextContent.Trim());
            // The schedule sheet (in the page, closed) carries its own chip to the same booking, so the page's row is the one that is not a chip.
            Assert.Single(cut.FindAll($"a[href='/s/{Slug}/book/{slotId}']:not(.shs-chip)"));
            Assert.Empty(cut.FindAll(".sh-booking-opens-at"));
        });
    }

    // #6824 — the teacher list is a fixed-height window (component-canon §6e): the rows sit inside a
    // focusable, named region, and the heading stays outside it.
    [Fact]
    public void Teachers_SitInsideOneFocusableNamedWindow()
    {
        var teacher = new StudioPublicTeacher(Guid.NewGuid(), "Тестова Практикиня", Guid.NewGuid(), null, "testova-praktykynia");

        var cut = RenderPage(teachers: [teacher]);

        cut.WaitForAssertion(() =>
        {
            var window = cut.Find(".sh-window");
            Assert.Equal("region", window.GetAttribute("role"));
            Assert.Equal("0", window.GetAttribute("tabindex"));
            Assert.False(string.IsNullOrWhiteSpace(window.GetAttribute("aria-label")));
            Assert.NotNull(window.QuerySelector("a.sh-teacher"));
            Assert.Null(window.QuerySelector(".sh-section-title"));
        });
    }

    // #3728 — a teacher with a Slug is offered as a link to `/p/{slug}`; one without stays plain text.
    // Both rows in the same render so "no link" cannot be explained by a fixture with no teacher at all.
    [Fact]
    public void Teachers_WithASlug_LinkToTheirPublicProfile_WithoutOneStayPlainText()
    {
        var linked = new StudioPublicTeacher(Guid.NewGuid(), "Тестова Практикиня", Guid.NewGuid(), null, "testova-praktykynia");
        var unlinked = new StudioPublicTeacher(Guid.NewGuid(), "Олена", null, null, null);

        var cut = RenderPage(teachers: [linked, unlinked]);

        cut.WaitForAssertion(() =>
        {
            // #5462 — the `<a>` is the whole row now (it carries `.sh-teacher`, avatar included), not
            // just the name, so the name assertion is scoped to `.sh-teacher-name` inside it.
            var link = cut.Find("a[href='/p/testova-praktykynia']");
            Assert.Equal("Тестова Практикиня", link.QuerySelector(".sh-teacher-name")!.TextContent);

            Assert.Contains("Олена", cut.Markup);
            Assert.DoesNotContain(cut.FindAll("a"), a => a.TextContent.Contains("Олена"));
        });
    }

    // #5462 — the row's own tap target. `.sh-teacher` used to sit on the `<li>` while a linked row's
    // `<a>` stayed inline-block around the name alone, so the real hit area was text-height, not the
    // 44px row the CSS min-height promised. Fixed by moving the row layout onto the `<a>`/`<span>`
    // itself — proven here structurally: the avatar sits INSIDE the anchor, not beside it.
    [Fact]
    public void TeacherRow_AnchorWrapsTheWholeRow_NotJustTheName()
    {
        var linked = new StudioPublicTeacher(Guid.NewGuid(), "Тестова Практикиня", Guid.NewGuid(), null, "testova-praktykynia");

        var cut = RenderPage(teachers: [linked]);

        cut.WaitForAssertion(() =>
        {
            var link = cut.Find("a.sh-teacher");
            Assert.NotNull(link.QuerySelector(".sh-teacher-av"));
            Assert.NotNull(link.QuerySelector(".sh-teacher-name"));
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
            var rows = cut.FindAll(".sh-teacher-av");
            Assert.Equal(2, rows.Count);

            var photoSlot = rows[0];
            var img = photoSlot.QuerySelector("image");
            Assert.NotNull(img);
            Assert.Equal("/media/margo.jpg", img!.GetAttribute("href"));
            Assert.Null(photoSlot.QuerySelector("text"));

            var initialSlot = rows[1];
            Assert.Null(initialSlot.QuerySelector("image"));
            Assert.Equal("О", initialSlot.QuerySelector("text")!.TextContent);
        });
    }

    // #6926 — the schedule card draws the teacher's face from the teachers the page already holds, matched on the roster
    // instructor id. Three cards, one per branch: a linked teacher with a photo, a teacher with none, and a slot naming no
    // instructor — so a card that shows the photo on every row, or on none, cannot pass.
    [Fact]
    public void ScheduleCard_ShowsTheTeachersPhoto_OnlyWhenThatTeacherHasOne()
    {
        var margo = new StudioPublicTeacher(Guid.NewGuid(), "Марго", Guid.NewGuid(), "/media/margo.jpg", null);
        var olena = new StudioPublicTeacher(Guid.NewGuid(), "Олена", Guid.NewGuid(), null, null);
        var withPhoto = Slot(Guid.NewGuid()) with { InstructorName = "Марго", InstructorId = margo.Id };
        var withoutPhoto = Slot(Guid.NewGuid()) with { InstructorName = "Олена", InstructorId = olena.Id };
        var noInstructor = Slot(Guid.NewGuid());

        var cut = RenderPage(teachers: [margo, olena], slots: [withPhoto, withoutPhoto, noInstructor]);

        cut.WaitForAssertion(() =>
        {
            var faces = cut.FindAll(".cls-teacher-face");
            Assert.Equal(2, faces.Count);
            var photo = faces.Single(f => f.QuerySelector("image") is not null);
            Assert.Equal("/media/margo.jpg", photo.QuerySelector("image")!.GetAttribute("href"));
            Assert.Equal("О", faces.Single(f => f.QuerySelector("image") is null).QuerySelector("text")!.TextContent);
            // Control: all three cards rendered.
            Assert.Equal(3, cut.FindAll(".cls-card").Count);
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

    [Fact]
    public void Plans_RowShowsNameTermsAndPrice_AndLinksToTheBuyRoute()
    {
        var planId = Guid.NewGuid();
        var cut = RenderPage(plans: [Plan(planId, "8-visit pass", visitCount: 8, validityDays: 60, priceKopecks: 560000)]);

        cut.WaitForAssertion(() =>
        {
            var row = cut.Find($"a[href='/s/{Slug}/buy/{planId}']");
            Assert.Contains("8-visit pass", row.TextContent);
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

    // #6825 (owner ruling 2026-10-02) — the schedule draws the classes-list card, so the fill is the shared dots plus
    // «booked of capacity» on one line, never the free-text «залишилось місць» / «Місце: N / M» of the old row.
    [Theory]
    [InlineData(1, "9 of 10")]
    [InlineData(4, "6 of 10")]
    public void ScheduleCard_ShowsTheFillAsDotsAndBookedOfCapacity(int available, string ratio)
    {
        var cut = RenderPage(slots: [SlotWithSeats(Guid.NewGuid(), available)]);

        cut.WaitForAssertion(() => Assert.Equal(ratio, cut.Find(".cls-card .fef-fill .ffd-ratio").TextContent.Trim()));
        Assert.Equal(6, cut.FindAll(".cls-card .fef-fill .ffd-dot").Count);
        Assert.Empty(cut.FindAll(".pub-fd-seats"));
    }

    // The classes-list card warms at the same <= 2 threshold; above it the card stays calm (the control).
    [Theory]
    [InlineData(2, true)]
    [InlineData(4, false)]
    public void ScheduleCard_WarmsAtTheFillingUpThreshold(int available, bool urgent)
    {
        var cut = RenderPage(slots: [SlotWithSeats(Guid.NewGuid(), available)]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-card")));
        Assert.Equal(urgent, cut.FindAll(".cls-card--urgent").Count == 1);
    }

    // #6825 — a one-to-one session keeps its #6767 reading on the home schedule too: the type word, never six dots and «1 з 1».
    [Fact]
    public void ScheduleCard_ForAnIndividualSession_ShowsNoDotsAndNoRatio()
    {
        var individual = Slot(Guid.NewGuid()) with { EventType = "Individual" };
        var cut = RenderPage(slots: [individual]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-card .fef-individual")));
        Assert.Empty(cut.FindAll(".cls-card .ffd-dot"));
        Assert.Empty(cut.FindAll(".cls-card .ffd-ratio"));
    }

    // #6910 — title, then the fact rows, as on the booking card; the day sits above the group because the card's
    // start row carries the time and not the weekday (#6825).
    [Fact]
    public void ScheduleCard_RendersTitleBeforeTheFactRows_UnderADayLabel()
    {
        var cut = RenderPage(slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var card = cut.Find(".cls-card");
            Assert.True(
                card.InnerHtml.IndexOf("cls-card-title", StringComparison.Ordinal)
                < card.InnerHtml.IndexOf("fef-row", StringComparison.Ordinal));
            Assert.Single(cut.FindAll(".sh-day-label"));
        });
    }

    // #3745 — a gated schedule keeps the card (and its field order) and loses only the booking affordance.
    [Fact]
    public void Gated_ScheduleCard_KeepsTheFieldOrder_AndOffersNoBookLink()
    {
        var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: DateTimeOffset.UtcNow.AddDays(5), slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var card = cut.Find(".cls-card");
            Assert.True(
                card.InnerHtml.IndexOf("cls-card-title", StringComparison.Ordinal)
                < card.InnerHtml.IndexOf("fef-row", StringComparison.Ordinal));
            Assert.Empty(cut.FindAll(".cls-book-btn"));
        });
    }

    // ── #4903 / relocated to list level by #5594 (owner ruling 2026-09-14): the trial-offer mark ──

    [Fact]
    public void PolicyEnabled_ShowsOneTrialLineAboveTheSchedule_NotOnEachRow()
    {
        var cut = RenderPage(
            trial: new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null),
            slots: [Slot(Guid.NewGuid()), Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-trial-line")));
        Assert.Contains("First class free", cut.Markup);
        Assert.Equal(2, cut.FindAll(".cls-card").Count);
    }

    [Fact]
    public void DiscountedPolicyEnabled_TrialLineCarriesThePrice()
    {
        var cut = RenderPage(
            trial: new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks: 20_000),
            slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-trial-line")));
        // #5594 — the amount, previously never shown anywhere on this mark.
        Assert.Contains("First class — 200\u00A0₴", cut.Markup);
    }

    [Fact]
    public void PolicyDisabled_ShowsNoTrialLine()
    {
        var cut = RenderPage(trial: TrialClassPolicyResult.Disabled, slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));
        Assert.Empty(cut.FindAll(".sh-trial-line"));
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

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));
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

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".sh-cards")));
        Assert.Empty(cut.FindAll(".sh-trial-line"));
    }

    // ── #5447 — Про студію ──
    //
    // The region did not exist before this change, so every absence assertion here carries its control in
    // the positive test above it: `.sh-about` must be findable when the studio wrote something, or "absent
    // when unset" is a claim about a selector that matches nothing anywhere.

    [Fact]
    public void AboutText_RendersAsItsOwnRegion_AboveTheSchedule()
    {
        var cut = RenderPage(about: "Простір для щоденної практики на Подолі.", slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Простір для щоденної практики на Подолі.", cut.Find(".sh-about").TextContent.Trim());

            // Reading order is the point of the region, not a detail of it: the studio says what it is
            // after the CTA and before the page says when you can come. Asserted on position, because a
            // region that renders in the wrong place still satisfies every "is it there" assertion.
            var markup = cut.Markup;
            Assert.True(markup.IndexOf("sh-cta", StringComparison.Ordinal)
                < markup.IndexOf("sh-about", StringComparison.Ordinal));
            Assert.True(markup.IndexOf("sh-about", StringComparison.Ordinal)
                < markup.IndexOf("Ранкова практика", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void NoAboutText_RendersNoRegionAtAll_NotAnEmptyOne()
    {
        var cut = RenderPage(about: null, slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".sh-about"));
            // No heading either — an empty "about us" announces a hole instead of filling one.
            Assert.DoesNotContain("Про студію", cut.Markup);
            // Control: the page itself rendered. Without this the assertions above pass for a blank page.
            Assert.NotNull(cut.Find("a.sh-cta"));
        });
    }

    // Blank-but-present is the same state as unset for the reader, and the tenant stores it as null —
    // but a DTO can still carry whitespace from a construction site that did not go through the domain.
    [Fact]
    public void WhitespaceAbout_IsTreatedAsUnset()
    {
        var cut = RenderPage(about: "   \n  ", slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".sh-about")));
    }

    // ── #5453 — Gallery ──
    //
    // The region did not exist before this change, so the absence assertion below carries its own
    // control the same way the About tests above do: `.gallery` (the shared Gallery.razor drum) must be
    // findable when the client supplies photos, or "absent when there are none" is a claim about a
    // selector that matches nothing anywhere.

    [Fact]
    public void GalleryImages_RenderTheSharedDrum_WithLazyLoadedPhotos()
    {
        var cut = RenderPage(
            about: "Простір для щоденної практики на Подолі.",
            galleryImages: ["/media/hall-1.jpg"],
            slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var img = cut.Find(".gallery-img");
            Assert.Equal("/media/hall-1.jpg", img.GetAttribute("src"));
            Assert.Equal("lazy", img.GetAttribute("loading"));

            // Reading order: region 4, after Про студію (region 3) and before Розклад (region 5) —
            // spec → Page regions. A region that renders in the wrong place still satisfies every
            // "is it there" assertion, so position is asserted explicitly, the same discipline the
            // About test above uses.
            var markup = cut.Markup;
            Assert.True(markup.IndexOf("sh-about", StringComparison.Ordinal)
                < markup.IndexOf("gallery-img", StringComparison.Ordinal));
            Assert.True(markup.IndexOf("gallery-img", StringComparison.Ordinal)
                < markup.IndexOf("Ранкова практика", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void NoGalleryImages_RendersNoRegionAtAll()
    {
        var cut = RenderPage(galleryImages: null, slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".gallery"));
            Assert.Empty(cut.FindAll(".sh-gallery-wrap"));
            // Control: the page itself rendered. Without this the assertion above passes for a blank page.
            Assert.NotNull(cut.Find("a.sh-cta"));
        });
    }

    [Fact]
    public void EmptyGalleryImages_RendersNoRegionAtAll_SameAsNull()
    {
        var cut = RenderPage(galleryImages: [], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".sh-gallery-wrap")));
    }

    // #6793 — a renting teacher is a row beside the studio's own, told apart by its second line alone. The
    // own teacher is the control: the same markup WITHOUT the line, so "no sub-line" is a statement about
    // the row and not about a region that rendered nothing.
    [Fact]
    public void RentingTeacher_RendersBesideOwnTeachers_WithTheRentsHallLine_AndLinksToTheirPage()
    {
        var own = new StudioPublicTeacher(Guid.NewGuid(), "Марія Савченко", null, null, null);
        var renter = new StudioPublicTeacher(Guid.NewGuid(), "Ірина Мельник", Guid.NewGuid(), null, "iryna-melnyk");

        var cut = RenderPage(teachers: [own], rentingTeachers: [renter], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll(".sh-teacher");
            Assert.Equal(2, rows.Count);
            Assert.Empty(rows[0].QuerySelectorAll(".sh-teacher-sub"));
            Assert.Contains("Ірина Мельник", rows[1].TextContent);
            Assert.Single(rows[1].QuerySelectorAll(".sh-teacher-sub"));
            Assert.Equal("/p/iryna-melnyk", rows[1].GetAttribute("href"));
            // A studio that has renters is not a studio with nothing published.
            Assert.Empty(cut.FindAll(".sh-empty"));
        });
    }

    [Fact]
    public void OnlyRenters_StillListsThem_WithoutTheEmptyLine()
    {
        var renter = new StudioPublicTeacher(Guid.NewGuid(), "Ірина Мельник", Guid.NewGuid(), null, "iryna-melnyk");

        var withRenter = RenderPage(rentingTeachers: [renter], slots: [Slot(Guid.NewGuid())]);
        withRenter.WaitForAssertion(() =>
        {
            Assert.Single(withRenter.FindAll(".sh-teacher"));
            Assert.Empty(withRenter.FindAll(".sh-empty"));
        });
    }

    [Fact]
    public void NoTeachersAndNoRenters_ShowsTheEmptyLine()
    {
        // A slot is given so the schedule region cannot be the source of the one `.sh-empty` asserted.
        var cut = RenderPage(slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".sh-teacher"));
            Assert.Single(cut.FindAll(".sh-empty"));
        });
    }

    [Fact]
    public void ARowWithATeacherName_ShowsIt_AndARowWithoutOneStaysSilent()
    {
        var named = Slot(Guid.NewGuid()) with { InstructorName = "Ірина Мельник" };

        var cut = RenderPage(slots: [named, Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var teacherLines = cut.FindAll(".cls-card-teacher");
            Assert.Single(teacherLines);
            Assert.Equal("Ірина Мельник", teacherLines[0].QuerySelector("span:last-child")!.TextContent.Trim());
            // Control: both rows rendered.
            Assert.Equal(2, cut.FindAll(".cls-card").Count);
        });
    }

    // ── #6926 — the hero's action group and the trial badge's place ──

    [Fact]
    public void MapCallAndTheCta_AreOneGroupOfKeys_InThatOrder()
    {
        var cut = RenderPage(telephone: "+380671857885", mapUrl: "https://maps.example/studio", slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var keys = cut.FindAll(".sh-actions > a.sh-act-key");
            Assert.Equal(3, keys.Count);
            Assert.Equal("https://maps.example/studio", keys[0].GetAttribute("href"));
            Assert.Equal("tel:+380671857885", keys[1].GetAttribute("href"));
            Assert.Equal($"/s/{Slug}/classes", keys[2].GetAttribute("href"));
            Assert.Empty(cut.FindAll(".sh-where a"));
        });
    }

    [Fact]
    public void WithNeitherMapNorPhone_TheGroupIsTheCtaAlone_NotAnEmptyKey()
    {
        var cut = RenderPage(slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var keys = cut.FindAll(".sh-actions > a.sh-act-key");
            Assert.Single(keys);
            Assert.Contains("sh-cta", keys[0].ClassList);
            Assert.Empty(cut.FindAll("a.sh-map, a.sh-tel"));
        });
    }

    [Fact]
    public void TheTrialBadge_SharesTheScheduleHeadingsLine()
    {
        var cut = RenderPage(
            trial: new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null),
            slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            var head = cut.Find(".sh-section-head");
            Assert.NotNull(head.QuerySelector("h2.sh-section-title"));
            Assert.NotNull(head.QuerySelector(".sh-trial-line"));
        });
    }

    [Fact]
    public void NoUpcomingSlots_ShowsNoTrialBadge_EvenWithAnOffer()
    {
        var cut = RenderPage(trial: new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".sh-section-head h2")));
        Assert.Empty(cut.FindAll(".sh-trial-line"));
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

    [Fact]
    public void ShelterInsideTheBuilding_ZeroMinutes_ReadsAsInTheBuilding_NotAsZeroMinutes()
    {
        var conditions = new StudioPublicConditions(
        [
            new StudioPublicConditionGroup("safety", "Світло й безпека",
                [new StudioPublicConditionItem("safety.shelter", "Укриття", IsOwn: false, ShelterWhere: "підвал", ShelterMinutes: 0)], []),
        ]);

        var cut = RenderPage(conditions: conditions);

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
        var cut = RenderPage(conditions: SomeConditions());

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
        var cut = RenderPage(conditions: SomeConditions());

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
        var cut = RenderPage(conditions: SomeConditions());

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
        var cut = RenderPage(conditions: null);

        cut.WaitForAssertion(() =>
        {
            // Control: the page did render its sections, so an absent region is a statement about this one.
            Assert.NotEmpty(cut.FindAll(".sh-section-title"));
            Assert.Empty(cut.FindAll("#sh-conditions-title"));
            Assert.Empty(cut.FindAll(".sh-cond-pill"));
        });
    }

    // ── #8390 — the phone's first screen is the shared PublicHero, sections as one row of tiles (D19-S2) ──

    [Fact]
    public void PhoneHero_DrawsTheSectionsAsOneRowOfTiles_EachOnlyWhenItsSectionExists()
    {
        var cut = RenderPage(
            plans: [Plan(Guid.NewGuid())],
            teachers: [new StudioPublicTeacher(Guid.NewGuid(), "Марія Бондар", null, null, null)],
            slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("pub-hero-screen--tiles", cut.Find(".pub-hero-screen").ClassName);
            var tiles = cut.FindAll(".pub-hero-tile");
            Assert.Equal(["Schedule", "Memberships", "Teachers"], tiles.Select(t => t.QuerySelector(".pub-hero-tile-label")!.TextContent.Trim()));
            Assert.Equal($"/s/{Slug}?sheet=sched", tiles[0].GetAttribute("href"));
            Assert.Equal($"/s/{Slug}?sheet=plans", tiles[1].GetAttribute("href"));
            Assert.Equal($"/s/{Slug}#sh-teachers", tiles[2].GetAttribute("href"));
            // A tile never jumps nowhere: «Абонементи» opens its sheet (tested below), «Викладачі» jumps to its section.
            Assert.Single(cut.FindAll("#sh-teachers"));
        });
    }

    // #8390 — the «Викладачі» sheet (board SpaceTeachers) opens on `?sheet=teachers` and lists the teachers who have a public
    // page; the control is the test above, where a teacher without one leaves the tile on the section.
    [Fact]
    public void TeachersSheet_OpensOnItsQuery_AndItsTileLeadsThere()
    {
        var teacher = new StudioPublicTeacher(Guid.NewGuid(), "Марія Бондар", null, null, "mariia-bondar");
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=teachers", teachers: [teacher], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("/p/mariia-bondar", Assert.Single(cut.FindAll("a.stt-row")).GetAttribute("href"));
            Assert.Equal("true", cut.Find(".shs-layer[data-sheet='teachers']").GetAttribute("data-open"));
            Assert.Equal($"/s/{Slug}?sheet=teachers", cut.Find(".pub-hero-tile[href$='sheet=teachers']").GetAttribute("href"));
        });
    }

    [Fact]
    public void TeachersSheet_WithNoTeacherThatHasAPage_DoesNotOpen()
    {
        var cut = RenderPage(
            navigateTo: $"/s/{Slug}?sheet=teachers",
            teachers: [new StudioPublicTeacher(Guid.NewGuid(), "Без сторінки", null, null, null)],
            slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-hero-tile")));
        Assert.Empty(cut.FindAll(".shs-layer[data-sheet='teachers']"));
    }

    // The control for the test above: a space with no plans, no teachers and no conditions shows only «Розклад» —
    // a tile that leads nowhere is worse than none.
    [Fact]
    public void PhoneHero_ASpaceWithNothingElse_ShowsOnlyTheScheduleTile()
    {
        var cut = RenderPage(slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".pub-hero-tile"));
            Assert.Equal("1", cut.Find(".pub-hero-tile-count").TextContent.Trim());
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
        Assert.DoesNotContain(cut.FindAll(".pub-hero-tile"), t => t.GetAttribute("href")!.EndsWith("sheet=halls", StringComparison.Ordinal));
    }

    [Fact]
    public void HallsSheet_OpensOnTheQueryParameter_AndTheTileLeadsToIt()
    {
        var cut = RenderPage(navigateTo: $"/s/{Slug}?sheet=halls", halls: [Hall("Світлий зал")], slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".shs-layer[data-sheet='halls'][data-open='true']")));
        Assert.Contains(cut.FindAll(".pub-hero-tile"), t => t.GetAttribute("href") == $"/s/{Slug}?sheet=halls");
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
        Assert.Equal($"/s/{Slug}?sheet=cond", cut.Find(".pub-hero-tile[href$='sheet=cond']").GetAttribute("href"));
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

    private sealed class FakeStudioPublicHomeClient(
        AvailableSlotDto[] slots, StudioPublicTeacher[] teachers, MembershipPlanDto[] plans, bool isBookingOpen, DateTimeOffset? bookingOpensAtUtc,
        string? logoRef = null, TrialClassPolicyResult? trial = null, string? about = null, string[]? galleryImages = null,
        StudioPublicTeacher[]? rentingTeachers = null, string? telephone = null, string? mapUrl = null,
        StudioPublicConditions? conditions = null, StudioPublicHall[]? halls = null) : IStudioPublicHomeClient
    {
        public Task<StudioPublicHome?> GetAsync(string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<StudioPublicHome?>(new StudioPublicHome(
                "Demo Studio", tenantSlug, "вул. Прикладна, 1", "Київ", telephone, mapUrl,
                slots, teachers, plans, isBookingOpen, bookingOpensAtUtc, logoRef, trial, about, galleryImages,
                RentingTeachers: rentingTeachers, Conditions: conditions, Halls: halls));
    }

    private sealed class FakePublicContentClient : IPublicContentClient
    {
        public Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(
            string tenantSlug, string slug, CancellationToken cancellationToken) => Task.FromResult<PublicContentPageDto?>(null);

        public Task<IReadOnlyList<StudioContentPageLink>> ListPublishedPagesAsync(
            string tenantSlug, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<StudioContentPageLink>>([]);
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
            Assert.Single(cut.FindAll(".sh-mark"));
            // Two words, two initials — StudioInitials' existing rule, unchanged by #4086.
            Assert.Equal("DS", cut.Find(".sh-mark-initial").TextContent);
            Assert.Empty(cut.FindAll(".sh-mark-img"));
        });
    }

    [Fact]
    public void Logo_RendersTheStudioMark_AtTheMediaRoute()
    {
        var cut = RenderPage(logoRef: "t.9f2c.a71b");

        cut.WaitForAssertion(() =>
        {
            var img = cut.Find(".sh-mark-img");
            // The ref is an opaque key; the page owns composing the /media/ prefix.
            Assert.Equal("/media/t.9f2c.a71b", img.GetAttribute("src"));
            // The fallback must be GONE, not merely covered — control for the assertion above.
            Assert.Empty(cut.FindAll(".sh-mark-initial"));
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
            var mark = cut.Find(".sh-mark");
            Assert.Equal("true", mark.GetAttribute("aria-hidden"));
            Assert.Empty(mark.QuerySelectorAll("a"));
            Assert.Equal(string.Empty, cut.Find(".sh-mark-img").GetAttribute("alt"));
        });
    }
}
