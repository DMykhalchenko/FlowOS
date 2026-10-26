using System.Globalization;
using System.Text.Json;
using Bunit;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2846 — the public discovery agenda: the four capacity states derived from the domain facts
// (PublicClassSlot.Status + Capacity − BookedCount), text + colour, cancelled inert, bookable states
// deep-linking to /s/{slug}/book/{id}.
public sealed class StudioClassesPageTests : FlowOSTestContext
{
    private static readonly Guid OpenId = Guid.NewGuid();
    private static readonly Guid FillingId = Guid.NewGuid();
    private static readonly Guid FullId = Guid.NewGuid();
    private static readonly Guid CancelledId = Guid.NewGuid();

    private IRenderedComponent<StudioClassesPage> RenderPage(params PublicClassSlot[] slots)
    {
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient(slots));
        return Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));
    }

    // #3518 — the map needs BOTH a usable tenant address and a configured platform Maps key; this helper
    // lets each map test control both independently instead of the address-only RenderPage above.
    private IRenderedComponent<StudioClassesPage> RenderPageWithNap(
        StudioNapProfile? nap, string? mapsApiKey, params PublicClassSlot[] slots)
    {
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient(slots, nap: nap));
        Services.AddSingleton<IConfiguration>(
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["GoogleMaps:BrowserApiKey"] = mapsApiKey })
                .Build());
        return Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));
    }

    // #5456 — a separate helper (rather than growing RenderPageWithNap's positional parameter list, which
    // every existing call site fills by position ahead of its trailing `params slots`).
    private IRenderedComponent<StudioClassesPage> RenderPageWithSubscribeUrl(
        string? subscribeUrl, params PublicClassSlot[] slots)
    {
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient(slots, subscribeUrl: subscribeUrl));
        return Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));
    }

    private static PublicClassSlot Slot(
        Guid id, int capacity, int booked, PublicClassStatus status, long? priceKopecks = 50_000,
        string? imageUrl = null, string? description = null) =>
        new(id, $"Class {id.ToString()[..4]}", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            capacity, booked, status, priceKopecks, InstructorName: null, ImageUrl: imageUrl, Description: description);

    // #5661 — the view_storefront marker must settle onto the shell once the page is interactive
    // (protects the OnAfterRender/_interactive gate that keeps it out of the prerendered HTML — see
    // docs/architecture/seo-analytics-attribution.md's Known emission defect note).
    [Fact]
    public void ViewStorefrontMarker_SettlesOnTheShell()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Equal("view_storefront", cut.Find(".cls-shell").GetAttribute("data-track-event")));
    }

    [Fact]
    public void Fill_ShowsBookedOfCapacity_AndBookLink()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));
        Assert.Equal("3 of 10", cut.Find(".ffd-ratio").TextContent);            // booked / capacity (#6749)
        Assert.Equal(2, cut.FindAll(".ffd-dot--on").Count);                    // ceil(6 * 3 / 10)
        Assert.Equal(6, cut.FindAll(".ffd-dot").Count);
        Assert.Contains(cut.FindAll("a.cls-book-btn"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{OpenId}");
    }

    [Fact]
    public void FillingUp_WarmsAndStillBooks()
    {
        var cut = RenderPage(Slot(FillingId, capacity: 10, booked: 9, PublicClassStatus.Open)); // 1 left

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card--urgent")));
        Assert.Equal("9 of 10", cut.Find(".ffd-ratio").TextContent);
        Assert.Equal(5, cut.FindAll(".ffd-dot--on").Count);                    // never six before the class is full
        Assert.Contains(cut.FindAll("a.cls-book-btn"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{FillingId}");
    }

    // #5446 — the class's own description on the agenda card: short text renders with no toggle, absent
    // renders no block at all (no empty div, no placeholder copy).
    [Fact]
    public void ShortDescription_Renders_WithNoExpandToggle()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, description: "A gentle flow."));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card-desc")));
        Assert.Equal("A gentle flow.", cut.Find(".cls-card-desc").TextContent);
        Assert.Empty(cut.FindAll(".cls-desc-toggle"));
    }

    [Fact]
    public void LongDescription_ClampsWithAToggle_ThatExpandsAndCollapsesInPlace()
    {
        var longText = new string('a', 141);
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, description: longText));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card-desc")));
        Assert.Empty(cut.FindAll(".cls-card-desc--expanded"));
        var toggle = cut.Find(".cls-desc-toggle");
        Assert.Equal("Show more", toggle.TextContent.Trim());

        toggle.Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card-desc--expanded")));
        Assert.Equal("Show less", cut.Find(".cls-desc-toggle").TextContent.Trim());

        cut.Find(".cls-desc-toggle").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cls-card-desc--expanded")));
        Assert.Equal("Show more", cut.Find(".cls-desc-toggle").TextContent.Trim());
    }

    [Fact]
    public void NoDescription_RendersNoBlock_AndNoPlaceholder()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));
        Assert.Empty(cut.FindAll(".cls-card-desc"));
        Assert.Empty(cut.FindAll(".cls-desc-toggle"));
    }

    [Fact]
    public void Full_ShowsTheFullTagInsteadOfDots_AndKeepsTheBookRoute()
    {
        var cut = RenderPage(Slot(FullId, capacity: 10, booked: 10, PublicClassStatus.Open)); // 0 left

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ffd-full")));
        Assert.Empty(cut.FindAll(".ffd-dot"));
        Assert.Equal("10 of 10", cut.Find(".ffd-ratio").TextContent);
        // Full still links to the book route — the booking page owns the waitlist branch.
        Assert.Contains(cut.FindAll("a.cls-book-btn"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{FullId}");
    }

    // #6767 — one seat has no meter: an open individual session says so and still books; a TAKEN one shows the full
    // chip and withholds the book link (no waitlist exists to offer). The group "Full" test above is the control —
    // the same booked == capacity numbers keep the link there, so the withholding is the event type's doing.
    [Fact]
    public void IndividualSession_Open_ShowsTheTypeWord_NoDots_AndKeepsTheBookLink()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 1, booked: 0, PublicClassStatus.Open) with { EventType = "Individual" });

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card .fef-individual")));
        Assert.Empty(cut.FindAll(".ffd-dot"));
        Assert.Empty(cut.FindAll(".ffd-ratio"));
        Assert.Contains(cut.FindAll("a.cls-book-btn"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{OpenId}");
    }

    [Fact]
    public void IndividualSession_Taken_ShowsFull_AndWithholdsTheBookLink()
    {
        var cut = RenderPage(Slot(FullId, capacity: 1, booked: 1, PublicClassStatus.Open) with { EventType = "Individual" });

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card .fef-individual")));
        Assert.Empty(cut.FindAll(".ffd-ratio"));
        Assert.Empty(cut.FindAll("a.cls-book-btn"));
    }

    [Fact]
    public void Cancelled_IsInert_NoBookLink()
    {
        var cut = RenderPage(Slot(CancelledId, capacity: 10, booked: 2, PublicClassStatus.Cancelled));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card--cancelled")));
        Assert.Single(cut.FindAll(".cls-spots--cancelled"));
        Assert.Empty(cut.FindAll(".ffd"));                                      // a cancelled class has no fill to state
        Assert.Empty(cut.FindAll("a.cls-book-btn"));                            // inert — no book affordance
    }

    // ── #3747: a slot that already started shows «Запис закрито», not a live book button ──
    //
    // The week/month windows are period-bounded ([WeekStart, WeekStart+7) / the month grid), unlike the
    // agenda's `from: UtcNow` query — so a BookingOpen slot whose class already began still comes back from
    // the read. Reproduced on staging: a Wednesday earlier in the current week showed a live «Записатися»
    // for a class that started the day before (#3747).

    private static PublicClassSlot SlotStartedToday(
        Guid id, int capacity, int booked, long? priceKopecks = 50_000) =>
        new(id, $"Class {id.ToString()[..4]}", DateTimeOffset.UtcNow.AddHours(-2), DateTimeOffset.UtcNow.AddHours(-1),
            capacity, booked, PublicClassStatus.Open, priceKopecks);

    [Fact]
    public void Started_ShowsBookingClosed_NoBookLink()
    {
        var cut = RenderPage(SlotStartedToday(OpenId, capacity: 10, booked: 3));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));
        Assert.Contains("Booking closed", cut.Markup);
        Assert.Empty(cut.FindAll("a.cls-book-btn"));
    }

    // Control: the same slot, moved to the future, keeps booking exactly as before — proves the assertion
    // above is about the started check and not some other reason the link is missing.
    [Fact]
    public void NotYetStarted_KeepsTheBookLink()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.cls-book-btn")));
        Assert.DoesNotContain("Booking closed", cut.Markup);
    }

    [Fact]
    public void Started_TakesPriorityOverFull_StillReadsBookingClosed()
    {
        var cut = RenderPage(SlotStartedToday(OpenId, capacity: 10, booked: 10)); // 0 left AND started

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));
        Assert.Contains("Booking closed", cut.Markup);
        Assert.Empty(cut.FindAll(".ffd"));
        Assert.Empty(cut.FindAll("a.cls-book-btn"));
    }

    // ── #3745: the tenant-level booking-acceptance gate, independent of any slot's own status ──

    [Fact]
    public void BookingGateClosed_NoStateRendersABookLink()
    {
        var opensAt = DateTimeOffset.UtcNow.AddDays(5);
        var nap = new StudioNapProfile("Demo Studio", null, null, null, null, IsBookingOpen: false, BookingOpensAtUtc: opensAt);

        var cut = RenderPageWithNap(
            nap, mapsApiKey: null,
            Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open),
            Slot(FullId, capacity: 10, booked: 10, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cls-card").Count));
        // The schedule stays informational: capacity text still renders...
        Assert.Contains("3 of 10", cut.Markup);
        Assert.Single(cut.FindAll(".ffd-full"));
        // ...but no card, in any capacity state, offers a book affordance the server would refuse.
        Assert.Empty(cut.FindAll("a.cls-book-btn"));
    }

    [Fact]
    public void BookingGateClosed_ShowsTheHonestOpensAtLine()
    {
        var opensAt = new DateTimeOffset(2026, 8, 28, 0, 0, 0, TimeSpan.Zero);
        var nap = new StudioNapProfile("Demo Studio", null, null, null, null, IsBookingOpen: false, BookingOpensAtUtc: opensAt);

        var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-booking-opens-at")));
    }

    // #3763 — the gate line must say the space itself is not open yet, not only that booking isn't.
    // Both halves read the same Tenant.BookingOpensAtUtc value; a visitor must never see the two
    // dates disagree.
    [Fact]
    public void BookingGateClosed_OpensAtLineNamesBothTheSpaceAndBooking()
    {
        InCulture("uk", () =>
        {
            var opensAt = new DateTimeOffset(2026, 8, 28, 0, 0, 0, TimeSpan.Zero);
            var nap = new StudioNapProfile("Demo Studio", null, null, null, null, IsBookingOpen: false, BookingOpensAtUtc: opensAt);

            var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open));

            cut.WaitForAssertion(() =>
            {
                var text = cut.Find(".cls-booking-opens-at").TextContent;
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

    // Control: a tenant nobody gated (the default on every existing StudioNapProfile construction, and
    // production behaviour for every tenant that predates #3745) must keep booking exactly as before.
    [Fact]
    public void BookingGateOpen_BookLinksRenderAsBefore()
    {
        var nap = new StudioNapProfile("Demo Studio", null, null, null, null);

        var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.cls-book-btn")));
        Assert.Empty(cut.FindAll(".cls-booking-opens-at"));
    }

    // ── #3391: the price the visitor needs BEFORE opening the booking flow ──

    [Fact]
    public void PricedSlot_ShowsTheAmountOnTheCard()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: 88_800));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card .fef-price")));
        Assert.Contains("888\u00A0₴", cut.Markup);
        Assert.Empty(cut.FindAll(".fef-price--free"));
    }

    [Fact]
    public void ZeroPrice_ReadsAsFree()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: 0));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card .fef-price--free")));
        Assert.DoesNotContain("₴", cut.Markup);
    }

    // An UNPRICED slot is booked with no payment at all (BookingPaymentFlowResolver keys off `> 0`, #2981),
    // so it is free — and must SAY so. A blank here would read as "cost unknown", the ambiguity the card
    // exists to settle (canon § Price).
    [Fact]
    public void NoPriceAtAll_ReadsAsFree_NotAsABlank()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: null));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card .fef-price--free")));
    }

    // #5445 — the cover the projection has carried since #3884 and no card rendered: it reached only
    // og:image, so a link shared into a messenger showed a photograph the page itself did not contain.
    [Fact]
    public void SlotWithCover_RendersTheImage_OnTheAgendaCard()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, imageUrl: "/media/cover-1"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));
        var img = cut.Find("img.cls-card-cover");
        Assert.Equal("/media/cover-1", img.GetAttribute("src"));
        Assert.Equal("lazy", img.GetAttribute("loading"));
        // Decorative: the title beside it already names the class, so an alt would repeat it once per
        // row — twenty identical announcements ahead of the twenty names that differ (canon § Cover image).
        Assert.Equal("", img.GetAttribute("alt"));
    }

    // #7381 — a cover whose request fails must leave no empty tile: the image opts in to js/app.js's error handling
    // (data-hide-on-error), and the card's CSS removes it once marked data-load-failed. The behaviour itself needs a browser.
    [Fact]
    public void TheCover_OptsInToBeingHiddenWhenItsRequestFails()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, imageUrl: "/media/cover-1"));

        cut.WaitForAssertion(() => Assert.True(cut.Find("img.cls-card-cover").HasAttribute("data-hide-on-error")));
    }

    // Absence is omission, not a placeholder: a studio that has uploaded nothing must not render a column
    // of identical grey squares, which reads as broken rather than as unphotographed (canon § Cover image).
    [Fact]
    public void SlotWithoutCover_RendersNoImageAndNoPlaceholder()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, imageUrl: null));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));
        Assert.Empty(cut.FindAll(".cls-card-cover"));
        Assert.Empty(cut.FindAll(".cls-card img"));
    }

    // The same inert-card rule that already drops the price: a cancelled class is not on offer, and a
    // photograph of it is an invitation.
    [Fact]
    public void CancelledSlot_ShowsNoCover_EvenWhenItHasOne()
    {
        var cut = RenderPage(Slot(CancelledId, capacity: 10, booked: 2, PublicClassStatus.Cancelled, imageUrl: "/media/cover-1"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card--cancelled")));
        Assert.Empty(cut.FindAll(".cls-card-cover"));
    }

    [Fact]
    public void CancelledSlot_ShowsNoPrice_ThereIsNothingToBuy()
    {
        var cut = RenderPage(Slot(CancelledId, capacity: 10, booked: 2, PublicClassStatus.Cancelled, priceKopecks: 88_800));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card--cancelled")));
        Assert.Empty(cut.FindAll(".fef-price"));
    }

    // #6910 — the card states its facts as the booking card does (FlowEventFacts): Початок, Тривалість, Записані, Ціна,
    // in that order, and its footer is the book affordance alone (spec § Card anatomy).
    [Fact]
    public void Card_StatesTheFactsInTheBookingCardOrder_AndTheFooterIsTheBookAffordanceAlone()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: 88_800));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card-footer")));
        var footer = cut.Find(".cls-card-footer").Children.Select(c => c.GetAttribute("class") ?? "").ToArray();
        Assert.Single(footer);
        Assert.Contains("cls-book-btn", footer[0]);

        var rows = cut.FindAll(".cls-card .fef-row");
        Assert.Equal(4, rows.Count);
        Assert.NotNull(rows[0].QuerySelector(".fef-when"));
        Assert.NotNull(rows[1].QuerySelector(".fef-dur"));
        Assert.NotNull(rows[2].QuerySelector(".ffd"));
        Assert.NotNull(rows[3].QuerySelector(".fef-price"));
    }

    // #6910 — a started class keeps its start and duration but states «Запис закрито» in place of seats left and a book link.
    [Fact]
    public void StartedClass_KeepsStartAndDuration_AndDropsTheFillRow()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open) with { StartUtc = DateTimeOffset.UtcNow.AddMinutes(-30), EndUtc = DateTimeOffset.UtcNow.AddMinutes(30) });

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card .fef-dur")));
        Assert.Empty(cut.FindAll(".cls-card .ffd"));
        Assert.Single(cut.FindAll(".cls-card-footer .cls-spots"));
        Assert.Empty(cut.FindAll("a.cls-book-btn"));
    }

    // #6749 — start + duration, never a start–end range.
    [Fact]
    public void FactRows_ShowStartAndDuration_NotAnEndTime()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card .fef-when-time")));
        Assert.DoesNotContain("–", cut.Find(".cls-card .fef-when").TextContent);
        Assert.Equal("1 h (60 min)", cut.Find(".cls-card .fef-dur").TextContent.Trim());
    }

    // #6749 — the teacher leads with a face: the photo when the read carries one, the initial otherwise.
    [Fact]
    public void Teacher_ShowsTheirPhoto_WhenTheReadCarriesOne()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open)
            with
        { InstructorName = "Ada Lovelace", TeacherAvatarRef = "t.abc.123" });

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-teacher-face")));
        Assert.Contains("/media/t.abc.123", cut.Find(".cls-teacher-face").InnerHtml);
        Assert.Contains("Ada Lovelace", cut.Find(".cls-card-teacher").TextContent);
    }

    [Fact]
    public void Teacher_WithNoPhoto_FallsBackToTheInitial()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open)
            with
        { InstructorName = "Ada Lovelace" });

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-teacher-face")));
        Assert.DoesNotContain("/media/", cut.Find(".cls-teacher-face").InnerHtml);
        Assert.Contains("A", cut.Find(".cls-teacher-face").TextContent);
    }

    [Fact]
    public void NoTeacher_RendersNoByline()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));
        Assert.Empty(cut.FindAll(".cls-card-teacher"));
        Assert.Empty(cut.FindAll(".cls-teacher-face"));
    }

    // ── #4903 / relocated to list level by #5594 (owner ruling 2026-09-14): the trial-offer mark ──

    private IRenderedComponent<StudioClassesPage> RenderPageWithTrial(TrialClassPolicyResult trial, params PublicClassSlot[] slots)
    {
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient(slots, trial: trial));
        return Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));
    }

    [Fact]
    public void FreePolicyEnabled_ShowsOneTrialLineAboveTheSchedule_NotOnTheCard()
    {
        var cut = RenderPageWithTrial(
            new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null),
            Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: 88_800));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-trial-line")));
        Assert.Contains("First class free", cut.Markup);
        // The line sits outside the card entirely, not inside its footer (canon § Trial offer mark).
        Assert.Empty(cut.Find(".cls-card-footer").QuerySelectorAll(".cls-trial-line"));
    }

    [Fact]
    public void DiscountedPolicyEnabled_ShowsOneTrialLineWithThePrice()
    {
        var cut = RenderPageWithTrial(
            new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks: 20_000),
            Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: 88_800));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-trial-line")));
        // #5594 — the amount, previously never shown anywhere on this mark.
        Assert.Contains("First class — 200\u00A0₴", cut.Markup);
    }

    // #5594 — proves the mark is list-level, not per-card: three priced slots still produce exactly
    // one line, where the pre-#5594 behaviour would have produced three.
    [Fact]
    public void MultiplePricedSlots_StillShowExactlyOneTrialLine()
    {
        var cut = RenderPageWithTrial(
            new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks: 20_000),
            Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: 88_800),
            Slot(FillingId, capacity: 10, booked: 9, PublicClassStatus.Open, priceKopecks: 50_000),
            Slot(FullId, capacity: 10, booked: 10, PublicClassStatus.Open, priceKopecks: 30_000));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-trial-line")));
    }

    [Fact]
    public void PolicyDisabled_ShowsNoTrialLine()
    {
        var cut = RenderPageWithTrial(
            TrialClassPolicyResult.Disabled,
            Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: 88_800));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card .fef-price")));
        Assert.Empty(cut.FindAll(".cls-trial-line"));
    }

    // #5594 supersedes this: the mark is no longer attached to any one row, so a free slot or a
    // cancelled slot elsewhere on the page no longer has anything to say about whether the studio-wide
    // line renders — only the policy's own Enabled flag does (canon § Trial offer mark).
    [Fact]
    public void PolicyEnabled_TrialLineShowsRegardlessOfIndividualSlotPriceOrStatus()
    {
        var cut = RenderPageWithTrial(
            new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null),
            Slot(CancelledId, capacity: 10, booked: 2, PublicClassStatus.Cancelled, priceKopecks: 88_800));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card--cancelled")));
        Assert.Single(cut.FindAll(".cls-trial-line"));
    }

    // ── #3963: the same price, in the field a crawler reads ──
    //
    // The card above is only half the surface. These assert the JSON-LD the head emits, which is where the
    // page had been telling a human the price and a crawler nothing. <HeadContent> reaches the markup only
    // alongside a <HeadOutlet> (the technique PractitionerDirectoryPageTests uses for its meta assertions).

    private IRenderedComponent<IComponent> RenderPageWithHead(params PublicClassSlot[] slots)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient(slots));
        return Render(builder =>
        {
            builder.OpenComponent<HeadOutlet>(0);
            builder.CloseComponent();
            builder.OpenComponent<StudioClassesPage>(1);
            builder.AddAttribute(2, nameof(StudioClassesPage.Slug), "demo-studio");
            builder.CloseComponent();
        });
    }

    // The ItemList the page emits, or null while it has none.
    private static JsonElement? ServiceList(IRenderedComponent<IComponent> cut)
    {
        foreach (var script in cut.FindAll("script[type='application/ld+json']"))
        {
            var doc = JsonDocument.Parse(script.TextContent).RootElement;
            if (doc.GetProperty("@type").GetString() == "ItemList"
                && doc.GetProperty("itemListElement").EnumerateArray()
                    .Any(e => e.GetProperty("item").GetProperty("@type").GetString() == "Service"))
            {
                return doc;
            }
        }

        return null;
    }

    [Fact]
    public void ServiceListMarkup_CarriesTheSamePriceTheCardShows()
    {
        var cut = RenderPageWithHead(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: 88_800));

        cut.WaitForAssertion(() => Assert.NotNull(ServiceList(cut)));
        Assert.Contains("888\u00A0₴", cut.Markup);

        var offers = ServiceList(cut)!.Value
            .GetProperty("itemListElement").EnumerateArray().Single()
            .GetProperty("item").GetProperty("offers");
        Assert.Equal("888.00", offers.GetProperty("price").GetString());
        Assert.Equal("UAH", offers.GetProperty("priceCurrency").GetString());
    }

    // The same rule the card already follows: a cancelled slot is inert and there is nothing to buy, so it
    // carries no price — and must carry none in the markup either, where nobody would see it.
    [Fact]
    public void CancelledSlot_IsAbsentFromTheServiceListMarkup()
    {
        var cut = RenderPageWithHead(
            Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: 88_800),
            Slot(CancelledId, capacity: 10, booked: 2, PublicClassStatus.Cancelled, priceKopecks: 45_000));

        cut.WaitForAssertion(() => Assert.NotNull(ServiceList(cut)));

        var names = ServiceList(cut)!.Value.GetProperty("itemListElement").EnumerateArray()
            .Select(e => e.GetProperty("item").GetProperty("name").GetString()).ToList();
        Assert.Equal([$"Class {OpenId.ToString()[..4]}"], names);
        Assert.DoesNotContain("450.00", ServiceList(cut)!.Value.ToString());
    }

    // A window of nothing but cancelled classes has no offering at all — an empty ItemList would be a
    // structurally valid statement that the studio offers zero services, which is not what it means.
    [Fact]
    public void AllCancelledWindow_EmitsNoServiceListAtAll()
    {
        var cut = RenderPageWithHead(Slot(CancelledId, capacity: 10, booked: 2, PublicClassStatus.Cancelled, priceKopecks: 45_000));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card--cancelled")));
        Assert.Null(ServiceList(cut));
    }

    [Fact]
    public void EmptyWindow_ShowsMessageWithAction_NotABlankList()
    {
        var cut = RenderPage(); // no slots

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-empty")));
        Assert.Single(cut.FindAll(".cls-empty-action"));                        // the one relevant next action
    }

    [Fact]
    public void NotFound_WhenStudioSlugDoesNotResolve()
    {
        // The fake returns a null studio name → not-found branch.
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient([], resolves: false));
        var cut = Render<StudioClassesPage>(p => p.Add(c => c.Slug, "nope"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-not-found")));
    }

    // ── S3: week + month views + switcher. A slot at noon today is deterministically inside both the
    //    current week (Monday-first) and the current month grid, whatever the run date/timezone. ──

    private static PublicClassSlot SlotToday(
        Guid id, int capacity, int booked, PublicClassStatus status, long? priceKopecks = 50_000)
    {
        // #3546: the week view windows in STUDIO time, so a slot seeded on the UTC date lands on the
        // previous studio day for the three hours after midnight in Kyiv — and on a Monday that is the
        // previous WEEK, so the row renders nowhere and the assertion reads as a broken week view. 09:00 UTC
        // was a fixed anchor safely clear of that window — until #3747 made "already started" a real check,
        // at which point a fixed 09:00 anchor itself goes stale for every run after 09:00 UTC. Anchor at
        // 09:00 when that is still ahead of "now" (i.e. the vast majority of runs, unaffected), otherwise an
        // hour past "now" — later than any run time, so the slot stays bookable either way.
        // #5253 — BOTH halves on the studio wall clock. The previous version compared a 09:00 UTC anchor
        // against UtcNow and fell back to `now.AddHours(1)`, which after 20:00 UTC is past midnight in
        // Kyiv: the slot was seeded on TOMORROW's studio day, and on a Sunday that is the next WEEK.
        // Staying inside the studio day is the property this fixture needs, so it is the one computed —
        // a UTC hour that happens to be inside it most of the time is not the same statement.
        var studioNow = StudioNow;
        var nine = studioNow.Date.AddHours(9);
        var startStudio = nine > studioNow ? nine : studioNow.AddMinutes(2);
        var start = StudioClock.FromWallClock(startStudio);
        return new(id, $"Class {id.ToString()[..4]}", start, start.AddHours(1), capacity, booked, status, priceKopecks);
    }

    // #5253 — the regression, and it is deliberately NOT written as "run it at an evening hour". The page
    // used to anchor its grid on DateTime.Today (the PROCESS clock) while placing every slot on its
    // studio day, so the two agreed on a developer machine in Kyiv and disagreed in a container, where
    // TZ is unset and the process runs in UTC. A test that depends on the host's zone or on the hour is
    // exactly the kind that was green all afternoon while the defect shipped.
    //
    // So the studio clock is FIXED at an instant where the two answers differ by a day and by a WEEK:
    // 22:30 UTC on Thursday is 00:30 Kyiv on FRIDAY. A slot on that studio Friday renders only if the
    // grid is anchored in studio time; anchored on the process day it falls outside the rendered week.
    // #7178 / DEC-163 — an online class has no hall, so the card says «Онлайн» where the place would be, still books,
    // and a card for an in-person class says nothing of the sort. The meeting link never reaches this surface.
    [Fact]
    public void OnlineSlot_SaysOnline_AndStillBooks()
    {
        var online = Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open) with { Format = "Online" };
        var inPerson = Slot(FillingId, capacity: 10, booked: 3, PublicClassStatus.Open);
        var cut = RenderPage(online, inPerson);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cls-card").Count));
        var onlineCard = cut.FindAll(".cls-card").Single(c => c.InnerHtml.Contains($"/book/{OpenId}", StringComparison.Ordinal));
        var inPersonCard = cut.FindAll(".cls-card").Single(c => c.InnerHtml.Contains($"/book/{FillingId}", StringComparison.Ordinal));
        Assert.Contains("Online", onlineCard.QuerySelector(".fef")!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Online", inPersonCard.QuerySelector(".fef")!.TextContent, StringComparison.Ordinal);
        Assert.NotNull(onlineCard.QuerySelector("a.cls-book-btn"));
    }

    [Fact]
    public void WeekGrid_AnchorsOnTheStudioDay_NotOnTheProcessDay()
    {
        var studioMidnightPassed = new DateTimeOffset(2027, 1, 14, 22, 30, 0, TimeSpan.Zero);
        var studioClock = new FlowOS.Web.Scheduling.StudioTime(
            new ConfigurationBuilder().Build(), new FixedClock(studioMidnightPassed));

        // Last registration wins, so this replaces the suite-wide StudioTime for this test only.
        Services.AddSingleton(studioClock);

        var startUtc = studioClock.FromWallClock(new DateTime(2027, 1, 15, 10, 0, 0));
        var cut = RenderPage(new PublicClassSlot(
            OpenId, "Class", startUtc, startUtc.AddHours(1), 10, 3, PublicClassStatus.Open, 50_000));

        SwitchTo(cut, 0); // Week

        cut.WaitForAssertion(() => Assert.Equal(7, cut.FindAll(".cls-week-col").Count));
        Assert.Single(cut.FindAll(".cls-week-row"));
    }

    // #5263 — #5253 fixed the grid's ANCHOR and GROUPING to run on the studio day, but left the fetch
    // window's boundary at UTC midnight of the studio-local date. A slot in the 2-3 hour gap between
    // studio midnight and UTC midnight is correctly grouped onto the window's first day but never
    // fetched at all — it silently disappears. Fixed studio instant (00:30 Kyiv Friday, same as the
    // anchor test) so the two boundaries provably differ rather than agreeing by coincidence of the
    // run's wall-clock hour.
    [Fact]
    public void WeekFetch_UsesTheStudioDayBoundary_NotUtcMidnight()
    {
        var studioMidnightPassed = new DateTimeOffset(2027, 1, 14, 22, 30, 0, TimeSpan.Zero);
        var studioClock = new FlowOS.Web.Scheduling.StudioTime(
            new ConfigurationBuilder().Build(), new FixedClock(studioMidnightPassed));
        Services.AddSingleton(studioClock);

        DateTimeOffset capturedFrom = default, capturedTo = default;
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient(
            [], onFetch: (from, to) => (capturedFrom, capturedTo) = (from, to)));
        var cut = Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));

        SwitchTo(cut, 0); // Week

        // Studio Friday 2027-01-15 → week Monday 2027-01-11. Its studio midnight is 2027-01-10T22:00Z
        // (Kyiv +2 in winter) — two hours before the UTC-midnight boundary the bug used.
        var studioMidnight = studioClock.StartOfDay(new DateTime(2027, 1, 11));
        cut.WaitForAssertion(() => Assert.Equal(studioMidnight, capturedFrom));
        Assert.NotEqual(new DateTimeOffset(2027, 1, 11, 0, 0, 0, TimeSpan.Zero), capturedFrom);
        Assert.Equal(studioClock.StartOfDay(new DateTime(2027, 1, 18)), capturedTo);
    }

    // Clicks a switcher segment (0 = Week, 1 = Month, 2 = List) and waits for the view to render.
    private static void SwitchTo(IRenderedComponent<StudioClassesPage> cut, int index)
    {
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-switcher button.seg-item")));
        cut.FindAll(".cls-switcher button.seg-item")[index].Click();
    }

    [Fact]
    public void Agenda_IsTheDefaultView_TheGridsAreNotInTheDom()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--agenda")));
        Assert.Empty(cut.FindAll(".cls-week-grid"));   // only the active view is rendered
        Assert.Empty(cut.FindAll(".cls-month-grid"));
    }

    [Fact]
    public void Switcher_OffersThreeSegments()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".cls-switcher button.seg-item").Count));
    }

    [Fact]
    public void WeekView_RendersSevenColumns_WithABookableSlot()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        SwitchTo(cut, 0); // Week

        cut.WaitForAssertion(() => Assert.Equal(7, cut.FindAll(".cls-week-col").Count));
        Assert.Single(cut.FindAll(".cls-week-row"));
        Assert.Contains(cut.FindAll("a.cls-book-btn"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{OpenId}");
    }

    [Fact]
    public void WeekRow_ShowsTheSameCapacityState_Full()
    {
        var cut = RenderPage(SlotToday(FullId, 10, 10, PublicClassStatus.Open)); // 0 left

        SwitchTo(cut, 0);

        // The capacity state is derived once and rendered identically in the week row.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-row .ffd-full")));
    }

    // #6749 — the week cell keeps the two facts that decide (start time, price) and the shared fill
    // indicator in its compact form; duration, teacher face and cover need width the cell does not have.
    [Fact]
    public void WeekRow_UsesTheCompactFillIndicator_AndDropsDurationAndTeacherFace()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open) with { InstructorName = "Ada Lovelace" });

        SwitchTo(cut, 0);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-row .ffd--compact")));
        Assert.Equal("3 of 10", cut.Find(".cls-week-row .ffd-ratio").TextContent);
        Assert.Empty(cut.FindAll(".cls-week-row .cls-card-dur"));
        Assert.Empty(cut.FindAll(".cls-week-row .cls-teacher-face"));
    }

    [Fact]
    public void WeekRow_Cancelled_IsInert_NoBookLink()
    {
        var cut = RenderPage(SlotToday(CancelledId, 10, 2, PublicClassStatus.Cancelled));

        SwitchTo(cut, 0);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-row--cancelled")));
        Assert.Empty(cut.FindAll("a.cls-book-btn"));
    }

    // #3391 — the price is shown identically in every view, the week row included.
    [Fact]
    public void WeekRow_ShowsTheSamePrice_AsTheAgendaCard()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open, priceKopecks: 88_800));

        SwitchTo(cut, 0); // Week

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-row .cls-price")));
        Assert.Contains("888\u00A0₴", cut.Markup);
    }

    [Fact]
    public void MonthView_ShowsDayDensityLines_AndTappingADayOpensItsAgenda()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        SwitchTo(cut, 1); // Month

        cut.WaitForAssertion(() => Assert.Equal(42, cut.FindAll(".cls-month-cell").Count));
        Assert.Single(cut.FindAll(".cls-month-lines"));   // one day carries a class
        Assert.Single(cut.FindAll(".cls-month-line"));

        // Tap the day that has classes → its agenda panel opens with the bookable card.
        cut.FindAll(".cls-month-cell").First(c => c.QuerySelector(".cls-month-lines") is not null).Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-panel .cls-card")));
        Assert.Contains(cut.FindAll(".cls-month-panel a.cls-book-btn"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{OpenId}");
        // The tap-day panel renders the agenda card, so it carries the price too (#3391) — the month CELLS
        // show density lines only, which is why this is the month view's one price assertion.
        Assert.Single(cut.FindAll(".cls-month-panel .fef-price"));
        // ...and the full (non-compact) fill indicator, the same one the list card draws (#6749).
        Assert.Single(cut.FindAll(".cls-month-panel .ffd"));
        Assert.Empty(cut.FindAll(".cls-month-panel .ffd--compact"));
    }

    // #5592 — a bare count said a day was busy but never what those classes were. Each line now colours by
    // the same capacity-state precedence the agenda/week rows already render as text (Capacity()).
    [Fact]
    public void MonthView_LineTone_MatchesTheSameCapacityStatePrecedenceAsTheRows()
    {
        var cut = RenderPage(
            SlotToday(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open),       // 7 left → open
            SlotToday(FillingId, capacity: 10, booked: 9, PublicClassStatus.Open),    // 1 left → urgent
            SlotToday(CancelledId, capacity: 10, booked: 2, PublicClassStatus.Cancelled));

        SwitchTo(cut, 1); // Month

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-lines")));
        var lines = cut.Find(".cls-month-lines").QuerySelectorAll(".cls-month-line");

        Assert.Equal(3, lines.Length);
        Assert.Contains(lines, l => l.ClassList.Contains("cls-month-line--open"));
        Assert.Contains(lines, l => l.ClassList.Contains("cls-month-line--urgent"));
        Assert.Contains(lines, l => l.ClassList.Contains("cls-month-line--cancelled"));
        Assert.Empty(cut.FindAll(".cls-month-more"));   // 3 slots, MonthMaxLines is 3 — no overflow yet
    }

    [Fact]
    public void MonthView_FullSlot_LineToneMatchesTheFullCapacityState()
    {
        var cut = RenderPage(SlotToday(FullId, capacity: 10, booked: 10, PublicClassStatus.Open)); // 0 left

        SwitchTo(cut, 1); // Month

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-line--full")));
    }

    // #3747 — a slot that has already started is checked ahead of Full/Filling-up/Spots-left, same as the
    // agenda/week rows; the month density line follows the same precedence.
    [Fact]
    public void MonthView_StartedSlot_LineToneMatchesTheClosedCapacityState()
    {
        var cut = RenderPage(SlotStartedToday(OpenId, capacity: 10, booked: 3));

        SwitchTo(cut, 1); // Month

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-line--closed")));
    }

    [Fact]
    public void MonthView_MoreSlotsThanMonthMaxLines_ShowsOverflowMark_AndCapsTheVisibleLines()
    {
        var cut = RenderPage(
            SlotToday(Guid.NewGuid(), 10, 3, PublicClassStatus.Open),
            SlotToday(Guid.NewGuid(), 10, 3, PublicClassStatus.Open),
            SlotToday(Guid.NewGuid(), 10, 3, PublicClassStatus.Open),
            SlotToday(Guid.NewGuid(), 10, 3, PublicClassStatus.Open));   // 4th slot pushes past MonthMaxLines (3)

        SwitchTo(cut, 1); // Month

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-lines")));
        var container = cut.Find(".cls-month-lines");

        Assert.Equal(3, container.QuerySelectorAll(".cls-month-line").Length);
        Assert.Single(container.QuerySelectorAll(".cls-month-more"));
        Assert.Equal("1 more", container.QuerySelector(".cls-month-more")!.TextContent);
    }

    // The lines are decorative; the exact count stays available to assistive tech via the cell button's own
    // aria-label (StudioClasses.MonthDayCount), unaffected by this change.
    [Fact]
    public void MonthView_DensityLines_AreAriaHidden_CellAriaLabelStillCarriesTheCount()
    {
        var cut = RenderPage(
            SlotToday(Guid.NewGuid(), 10, 3, PublicClassStatus.Open),
            SlotToday(Guid.NewGuid(), 10, 3, PublicClassStatus.Open));

        SwitchTo(cut, 1); // Month

        cut.WaitForAssertion(() =>
            Assert.Contains(cut.FindAll(".cls-month-cell"), c => c.QuerySelector(".cls-month-lines") is not null));
        var cell = cut.FindAll(".cls-month-cell").First(c => c.QuerySelector(".cls-month-lines") is not null);

        Assert.Equal("true", cell.QuerySelector(".cls-month-lines")!.GetAttribute("aria-hidden"));
        Assert.Contains("2 classes", cell.GetAttribute("aria-label"));
    }

    // #5738 — the day cell's aria-label used the genitive-plural noun («занять») for every count,
    // including one and two, which need the Slavic "One"/"Few" form («заняття») instead.
    [Theory]
    [InlineData(1, "заняття")]
    [InlineData(2, "заняття")]
    public void MonthView_UkrainianCulture_CellAriaLabelUsesTheCorrectPluralForm(int slotCount, string expectedNoun)
    {
        InCulture("uk", () =>
        {
            var slots = Enumerable.Range(0, slotCount)
                .Select(_ => SlotToday(Guid.NewGuid(), 10, 3, PublicClassStatus.Open))
                .ToArray();
            var cut = RenderPage(slots);

            SwitchTo(cut, 1); // Month

            cut.WaitForAssertion(() =>
                Assert.Contains(cut.FindAll(".cls-month-cell"), c => c.QuerySelector(".cls-month-lines") is not null));
            var cell = cut.FindAll(".cls-month-cell").First(c => c.QuerySelector(".cls-month-lines") is not null);

            Assert.Contains($"{slotCount} {expectedNoun}", cell.GetAttribute("aria-label"));
        });
    }

    // ── #3667: an empty WEEK and an empty MONTH say so, like the agenda already did ──
    //
    // The empty state existed in one view of three. A desktop visitor lands on week/month, and there an
    // empty period rendered seven columns of aria-hidden middots, or a grid of disabled cells, with no
    // message at all — indistinguishable from broken booking, which is what raised #3667 (staging held
    // five slots, every one in the past). `EmptyWindow_ShowsMessageWithAction_NotABlankList` above stayed
    // green throughout, because it only ever looked at the agenda.

    [Fact]
    public void WeekView_Empty_ShowsMessageWithAction_NotAGridOfDots()
    {
        var cut = RenderPage(); // no slots

        SwitchTo(cut, 0); // Week

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--week .cls-empty")));
        Assert.Single(cut.FindAll(".cls-view--week .cls-empty-action"));
        Assert.Empty(cut.FindAll(".cls-week-grid"));    // the grid is replaced, not annotated
        Assert.Empty(cut.FindAll(".cls-week-none"));
        // Paging survives, and it is the way onward: the next class may be one press of «next» away.
        Assert.Equal(2, cut.FindAll(".cls-view--week .cls-page-btn").Count);
    }

    [Fact]
    public void MonthView_Empty_ShowsMessageWithAction_NotAGridOfDisabledCells()
    {
        var cut = RenderPage(); // no slots

        SwitchTo(cut, 1); // Month

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--month .cls-empty")));
        Assert.Single(cut.FindAll(".cls-view--month .cls-empty-action"));
        Assert.Empty(cut.FindAll(".cls-month-grid"));
        Assert.Empty(cut.FindAll(".cls-month-cell"));
        Assert.Equal(2, cut.FindAll(".cls-view--month .cls-page-btn").Count);
    }

    // The positive half of the two above: with a class in the period the grid is what renders and the
    // empty block is absent. Without this, both assertions above would pass against a view that renders
    // the empty state unconditionally — the same shape as an absence assertion with no control.
    [Fact]
    public void WeekAndMonth_WithAClass_RenderTheGrid_AndNoEmptyBlock()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        SwitchTo(cut, 0); // Week
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-grid")));
        Assert.Empty(cut.FindAll(".cls-view--week .cls-empty"));

        SwitchTo(cut, 1); // Month
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-grid")));
        Assert.Empty(cut.FindAll(".cls-view--month .cls-empty"));
    }

    // ── #3518: the embedded studio-location map ──

    [Fact]
    public void MapRenders_WhenAddressAndKeyAreBothPresent()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, null);
        var cut = RenderPageWithNap(nap, "test-browser-key", Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-map iframe")));
        var src = cut.Find(".cls-map iframe").GetAttribute("src");
        Assert.StartsWith("https://www.google.com/maps/embed/v1/place?key=test-browser-key&q=", src);
        Assert.Contains("Khreshchatyk", src);
        Assert.Contains("Kyiv", src);
    }

    [Fact]
    public void MapIsOmitted_WhenTenantHasNoStreetAddress()
    {
        var nap = new StudioNapProfile("Demo Studio", null, null, null, null);
        var cut = RenderPageWithNap(nap, "test-browser-key", Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-card")));
        Assert.Empty(cut.FindAll(".cls-map"));
    }

    [Fact]
    public void MapIsOmitted_WhenNoMapsKeyIsConfigured()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, null);
        var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-card")));
        Assert.Empty(cut.FindAll(".cls-map"));
    }

    // #4518 — the bug this page's own comment used to describe as unreachable: a key that IS configured
    // and the tenant DOES have an address, but the probe reports the key is refused. Before #4518 this
    // combination rendered the iframe anyway and let Google's own error box reach the public visitor;
    // now the section omits cleanly, same as the no-key/no-address cases above.
    [Fact]
    public void MapIsOmitted_WhenKeyIsConfiguredButProbeReportsRefused()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, null);
        Services.AddSingleton<FlowOS.Web.Maps.IGoogleMapsEmbedKeyProbe>(new RefusedGoogleMapsEmbedKeyProbe());
        var cut = RenderPageWithNap(nap, "test-browser-key", Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-card")));
        Assert.Empty(cut.FindAll(".cls-map"));
        // The directions deep-link shares only the address dependency (#3522), not the key/probe — it
        // must keep rendering exactly as it does with no key configured at all.
        Assert.Contains(cut.FindAll(".cls-studio-link"),
            a => a.GetAttribute("href")?.StartsWith("https://www.google.com/maps/dir/") == true);
    }

    private sealed class RefusedGoogleMapsEmbedKeyProbe : FlowOS.Web.Maps.IGoogleMapsEmbedKeyProbe
    {
        public bool IsUsable(string apiKey, string refererOrigin) => false;
    }

    // ── #3522: the Get-directions deep link ──

    [Fact]
    public void DirectionsLinkRenders_WithAddressAsDestination()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, null);
        var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-studio-link")));
        var href = cut.FindAll(".cls-studio-link")
            .Select(a => a.GetAttribute("href"))
            .Single(h => h is not null && h.StartsWith("https://www.google.com/maps/dir/"));

        Assert.Contains("api=1&destination=", href);
        Assert.Contains(Uri.EscapeDataString("12 Khreshchatyk St, Kyiv"), href);
    }

    // The whole placement decision in one assertion: directions must NOT inherit the map's key
    // dependency. The key is configured in no environment, so had the link been nested in or gated with
    // the map, this feature would have been invisible everywhere while looking shipped.
    [Fact]
    public void DirectionsLinkRenders_EvenWithNoMapsKey_WhileTheMapDoesNot()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, null);
        var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-card")));
        Assert.Empty(cut.FindAll(".cls-map"));
        Assert.Contains(cut.FindAll(".cls-studio-link"),
            a => a.GetAttribute("href")?.StartsWith("https://www.google.com/maps/dir/") == true);
    }

    [Fact]
    public void DirectionsLinkIsOmitted_WhenTenantHasNoStreetAddress()
    {
        var nap = new StudioNapProfile("Demo Studio", null, "Kyiv", null, null);
        var cut = RenderPageWithNap(nap, "test-browser-key", Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-card")));
        Assert.DoesNotContain("maps/dir/", cut.Markup);
    }

    // A locality on its own must not become the destination: routing every address-less studio to its
    // city centre is worse than omitting the link, because it looks like it worked.
    [Fact]
    public void DirectionsDestination_IsStreetOnly_WhenLocalityIsAbsent()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", null, null, null);
        var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-studio-link")));
        var href = cut.FindAll(".cls-studio-link")
            .Select(a => a.GetAttribute("href"))
            .Single(h => h is not null && h.StartsWith("https://www.google.com/maps/dir/"));

        Assert.EndsWith(Uri.EscapeDataString("12 Khreshchatyk St"), href);
    }

    // The GBP link and the directions link are independent affordances on the same row: a tenant with an
    // address but no Business Profile still gets directions, which is the common case. Two tests rather
    // than one with two renders — bUnit refuses service registration after the first render.
    [Fact]
    public void DirectionsRendersAlone_WhenTenantHasNoBusinessProfile()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, null);
        var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-studio-link")));
        Assert.StartsWith("https://www.google.com/maps/dir/", cut.Find(".cls-studio-link").GetAttribute("href"));
    }

    [Fact]
    public void DirectionsAndGbpLink_BothRender_WhenBothAreAvailable()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, "https://maps.google.com/demo");
        var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cls-studio-link").Count));
        var hrefs = cut.FindAll(".cls-studio-link").Select(a => a.GetAttribute("href")).ToList();
        Assert.Contains(hrefs, h => h == "https://maps.google.com/demo");
        Assert.Contains(hrefs, h => h?.StartsWith("https://www.google.com/maps/dir/") == true);
    }

    // ── #5454: filters (teacher / discipline / hall) ──

    // #5470 code review — a hall filter keyed by HallId, not HallName (Hall.Create/Update enforce no
    // per-tenant name uniqueness). Most tests below only care about distinct-by-NAME collapsing, so a
    // hallId not explicitly given is derived deterministically from the name (stable across repeated
    // calls, same as production's real hall identity persisting across paged windows) — the tests that
    // exercise the fix itself (TwoHalls_SharingADisplayName below) pass explicit, distinct ids instead.
    private readonly Dictionary<string, Guid> _hallIdsByName = [];

    private Guid? HallIdFor(string? hallName) =>
        hallName is null
            ? null
            : _hallIdsByName.TryGetValue(hallName, out var existing)
                ? existing
                : _hallIdsByName[hallName] = Guid.NewGuid();

    private PublicClassSlot SlotWith(
        Guid id, Guid? instructorId = null, string? instructorName = null, string? discipline = null,
        string? hallName = null, Guid? hallId = null) =>
        new(id, $"Class {id.ToString()[..4]}", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            10, 0, PublicClassStatus.Open, 50_000, InstructorName: instructorName, InstructorId: instructorId,
            Discipline: discipline, HallName: hallName, HallId: hallId ?? HallIdFor(hallName));

    [Fact]
    public void SingleDistinctValuePerDimension_RendersNoFilterRow()
    {
        // The reference tenant's own shape: one teacher, one discipline, one hall — the issue's own
        // "costs nothing today" framing, verified as zero-row rather than a disabled/greyed row.
        var adaId = Guid.NewGuid();
        var cut = RenderPage(
            SlotWith(Guid.NewGuid(), adaId, "Ada Lovelace", "Vinyasa", "Studio A"),
            SlotWith(Guid.NewGuid(), adaId, "Ada Lovelace", "Vinyasa", "Studio A"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-card")));
        Assert.Empty(cut.FindAll(".cls-filters"));
        Assert.Empty(cut.FindAll(".cls-filter"));
    }

    [Fact]
    public void TwoInstructors_RendersInstructorFilter_ThatNarrowsToOneTeacher()
    {
        var adaId = Guid.NewGuid();
        var graceId = Guid.NewGuid();
        var cut = RenderPage(
            SlotWith(Guid.NewGuid(), adaId, "Ada Lovelace"),
            SlotWith(Guid.NewGuid(), graceId, "Grace Hopper"));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cls-card").Count));
        Assert.Single(cut.FindAll(".cls-filter"));

        cut.Find(".cls-filter-trigger").Click();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".cls-filter-row").Count)); // Усі + 2 teachers

        cut.FindAll(".cls-filter-row").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));
        Assert.Contains("Ada Lovelace", cut.Markup);
        Assert.DoesNotContain("Grace Hopper", cut.Markup);
    }

    [Fact]
    public void ClearingFilter_ViaAll_RestoresEveryCard()
    {
        var cut = RenderPage(
            SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Ada Lovelace"),
            SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Grace Hopper"));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cls-card").Count));
        cut.Find(".cls-filter-trigger").Click();
        cut.FindAll(".cls-filter-row").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));

        cut.Find(".cls-filter-trigger").Click();
        cut.FindAll(".cls-filter-row").Single(r => r.TextContent.Trim() == "All").Click();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cls-card").Count));
    }

    [Fact]
    public void TwoFilters_CombineByAnd_NotOr()
    {
        var adaId = Guid.NewGuid();
        var graceId = Guid.NewGuid();
        // Ada teaches Vinyasa and Yin; Grace teaches only Vinyasa — Ada+Yin should match exactly one card.
        var cut = RenderPage(
            SlotWith(Guid.NewGuid(), adaId, "Ada Lovelace", "Vinyasa"),
            SlotWith(Guid.NewGuid(), adaId, "Ada Lovelace", "Yin"),
            SlotWith(Guid.NewGuid(), graceId, "Grace Hopper", "Vinyasa"));

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".cls-card").Count));
        Assert.Equal(2, cut.FindAll(".cls-filter").Count); // instructor + discipline (both have >1 distinct value)

        cut.FindAll(".cls-filter-trigger")[0].Click(); // instructor
        cut.FindAll(".cls-filter-row").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cls-card").Count)); // Ada's two

        cut.FindAll(".cls-filter-trigger")[1].Click(); // discipline
        cut.FindAll(".cls-filter-row").Single(r => r.TextContent.Contains("Yin")).Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card"))); // Ada AND Yin
    }

    // A combination that matches nothing reuses the same period-scoped empty state — no blank grid, no
    // new copy (canon § Filters → "Matches nothing").
    [Fact]
    public void FilterCombinationMatchingNothing_ShowsThePeriodEmptyState_NotABlankGrid()
    {
        var adaId = Guid.NewGuid();
        var graceId = Guid.NewGuid();
        var cut = RenderPage(
            SlotWith(Guid.NewGuid(), adaId, "Ada Lovelace", hallName: "Studio A"),
            SlotWith(Guid.NewGuid(), graceId, "Grace Hopper", hallName: "Studio B"));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cls-card").Count));
        Assert.Equal(2, cut.FindAll(".cls-filter").Count); // instructor + hall

        cut.FindAll(".cls-filter-trigger")[0].Click(); // instructor
        cut.FindAll(".cls-filter-row").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));

        cut.FindAll(".cls-filter-trigger")[1].Click(); // hall — Ada never taught in Studio B
        cut.FindAll(".cls-filter-row").Single(r => r.TextContent.Contains("Studio B")).Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-empty")));
        Assert.Empty(cut.FindAll(".cls-card"));
        Assert.Single(cut.FindAll(".cls-empty-action")); // the existing empty state's one next action, reused
    }

    // #5470 code review — two distinct halls sharing a display name (Hall.Create/Update enforce no
    // per-tenant name uniqueness) must render as TWO filter rows, not collapse into one, and selecting
    // either must not match the other's slots. Before the fix, the hall filter matched on HallName
    // alone and this scenario silently merged both rooms under one chip.
    [Fact]
    public void TwoHalls_SharingADisplayName_RenderAsDistinctRows_AndDoNotMergeWhenFiltered()
    {
        var studioAId = Guid.NewGuid();
        var studioBId = Guid.NewGuid();
        var cut = RenderPage(
            SlotWith(Guid.NewGuid(), hallName: "Studio", hallId: studioAId) with { Title = "Room 1 class" },
            SlotWith(Guid.NewGuid(), hallName: "Studio", hallId: studioBId) with { Title = "Room 2 class" });

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cls-card").Count));
        Assert.Single(cut.FindAll(".cls-filter")); // hall is the only dimension with >1 distinct value

        cut.Find(".cls-filter-trigger").Click();
        // Усі + 2 halls — same-named halls must NOT collapse into one row.
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".cls-filter-row").Count));

        cut.FindAll(".cls-filter-row")[1].Click(); // the first named "Studio" row = studioAId

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));
        Assert.Contains("Room 1 class", cut.Markup);
        Assert.DoesNotContain("Room 2 class", cut.Markup);
    }

    [Fact]
    public void ChangingPeriod_PreservesTheActiveFilter()
    {
        var adaId = Guid.NewGuid();
        var graceId = Guid.NewGuid();
        var cut = RenderPage(
            SlotToday(adaId, 10, 3, PublicClassStatus.Open) with { InstructorId = adaId, InstructorName = "Ada Lovelace" },
            SlotToday(graceId, 10, 3, PublicClassStatus.Open) with { InstructorId = graceId, InstructorName = "Grace Hopper" });

        SwitchTo(cut, 0); // Week
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-filter-trigger")));
        cut.Find(".cls-filter-trigger").Click();
        cut.FindAll(".cls-filter-row").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();
        cut.WaitForAssertion(() => Assert.Contains("Ada Lovelace", cut.Find(".cls-filter-val").TextContent));

        cut.FindAll(".cls-page-btn")[1].Click(); // next week

        cut.WaitForAssertion(() => Assert.Contains("Ada Lovelace", cut.Find(".cls-filter-val").TextContent));
    }

    // A week fetch is 7 calendar days of the studio's zone, so across a DST change its elapsed length is
    // 7 days ± 1 hour — an exact `to - from == 7 days` check silently stops matching the week that holds
    // the change (Kyiv: last Sunday of March / October) and every slot for that window disappears.
    private static bool IsWeekWindow(DateTimeOffset from, DateTimeOffset to) =>
        Math.Abs((to - from).TotalHours - 7 * 24) <= 1;

    // Regression (found in review before this landed): paging into a period whose distinct-value count
    // for the active filter's dimension drops to ≤1 must CLEAR the stale key, not silently keep
    // excluding slots behind a trigger that has quietly disappeared.
    [Fact]
    public void PagingIntoAPeriodWhereTheFilteredTeacherNoLongerTeaches_ClearsTheStaleFilter()
    {
        var adaId = Guid.NewGuid();
        var graceId = Guid.NewGuid();

        // A slot inside whatever WINDOW is currently being requested (`from`), not anchored to "today" —
        // paging changes which week is fetched, and a fixed-today slot would fall outside every window
        // except the first, making every filtered week render zero rows regardless of the app's own
        // behaviour. `to - from == 7 days` identifies a week fetch (vs. the agenda's own initial fetch).
        DateTimeOffset? firstWeekFrom = null;
        PublicClassSlot[] SlotsFor(DateTimeOffset from, DateTimeOffset to)
        {
            if (!IsWeekWindow(from, to)) return [];
            var start = from.AddDays(1).AddHours(10);
            if (firstWeekFrom is null)
            {
                firstWeekFrom = from;
                return
                [
                    SlotWith(adaId, adaId, "Ada Lovelace") with { StartUtc = start, EndUtc = start.AddHours(1) },
                    SlotWith(graceId, graceId, "Grace Hopper") with { StartUtc = start, EndUtc = start.AddHours(1) },
                ];
            }
            // Week two: only Grace teaches — the instructor dimension drops to a single distinct value.
            var graceOnlyId = Guid.NewGuid();
            return [SlotWith(graceOnlyId, graceId, "Grace Hopper") with { StartUtc = start, EndUtc = start.AddHours(1) }];
        }
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient([], slotsPerWindow: SlotsFor));
        var cut = Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));

        SwitchTo(cut, 0); // Week
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-filter-trigger")));
        cut.Find(".cls-filter-trigger").Click();
        cut.FindAll(".cls-filter-row").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-row")));

        cut.FindAll(".cls-page-btn")[1].Click(); // next week — only Grace teaches here

        // The trigger disappears (one distinct teacher left)...
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cls-filter")));
        // ...and Grace's class renders — the stale "Ada" key must not still be excluding it (the week row
        // itself carries no teacher name, so the count is the assertion, not the row's text).
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-row")));
    }

    // The narrower case the review also flagged: the trigger STAYS visible (still >1 distinct value),
    // but the previously-selected key is no longer among the new period's options. The label must not
    // silently read "Усі" while still excluding slots behind the stale key.
    [Fact]
    public void PagingIntoAPeriodWhereTheFilteredHallIsAbsent_ButAnotherHallRemains_ClearsTheStaleFilter()
    {
        // See the sibling test above for why slots are built window-relative rather than "today".
        DateTimeOffset? firstWeekFrom = null;
        PublicClassSlot[] SlotsFor(DateTimeOffset from, DateTimeOffset to)
        {
            if (!IsWeekWindow(from, to)) return [];
            var start = from.AddDays(1).AddHours(10);
            if (firstWeekFrom is null)
            {
                firstWeekFrom = from;
                return
                [
                    SlotWith(Guid.NewGuid(), hallName: "Studio A") with { StartUtc = start, EndUtc = start.AddHours(1) },
                    SlotWith(Guid.NewGuid(), hallName: "Studio B") with { StartUtc = start, EndUtc = start.AddHours(1) },
                ];
            }
            // Week two: Studio A is gone, but Studio C shows up — still 2 distinct halls, so the trigger
            // survives, but the previously-selected "Studio A" key names nothing in this window.
            return
            [
                SlotWith(Guid.NewGuid(), hallName: "Studio B") with { StartUtc = start, EndUtc = start.AddHours(1) },
                SlotWith(Guid.NewGuid(), hallName: "Studio C") with { StartUtc = start, EndUtc = start.AddHours(1) },
            ];
        }
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient([], slotsPerWindow: SlotsFor));
        var cut = Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));

        SwitchTo(cut, 0); // Week
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-filter-trigger")));
        cut.Find(".cls-filter-trigger").Click();
        cut.FindAll(".cls-filter-row").Single(r => r.TextContent.Contains("Studio A")).Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-row")));

        cut.FindAll(".cls-page-btn")[1].Click(); // next week — Studio A is gone, Studio B + C remain

        // The trigger survives (still 2 distinct halls) and must read "All" — not the stale "Studio A" —
        // and both of the new window's classes must render, not zero.
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cls-week-row").Count));
        Assert.Single(cut.FindAll(".cls-filter"));
        Assert.Equal("All", cut.Find(".cls-filter-val").TextContent.Trim());
        Assert.Empty(cut.FindAll(".has-val"));
    }

    [Fact]
    public void BookLink_CarriesNoFilterState_WhenAFilterIsActive()
    {
        var adaId = Guid.NewGuid();
        var cut = RenderPage(
            SlotWith(adaId, Guid.NewGuid(), "Ada Lovelace"),
            SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Grace Hopper"));

        cut.Find(".cls-filter-trigger").Click();
        cut.FindAll(".cls-filter-row").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.cls-book-btn")));
        var href = cut.Find("a.cls-book-btn").GetAttribute("href");
        Assert.Equal($"/s/demo-studio/book/{adaId}", href);
        Assert.DoesNotContain("?", href);
    }

    private sealed class FakePublicScheduleClient(
        PublicClassSlot[] slots, bool resolves = true, StudioNapProfile? nap = null, TrialClassPolicyResult? trial = null,
        Action<DateTimeOffset, DateTimeOffset>? onFetch = null,
        // #5454 — lets a test vary what a window returns by (from, to), rather than always the same fixed
        // set: a paging test needs the SECOND window to genuinely differ from the first.
        Func<DateTimeOffset, DateTimeOffset, PublicClassSlot[]>? slotsPerWindow = null,
        // #5456 — null (default) matches "studio has not enabled its feed": no subscribe link renders.
        string? subscribeUrl = null) : IPublicScheduleClient
    {
        public Task<(string? StudioName, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial)> GetPublicCalendarAsync(
            string tenantSlug, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        {
            onFetch?.Invoke(from, to);
            var windowSlots = slotsPerWindow?.Invoke(from, to) ?? slots;
            return Task.FromResult<(string?, IReadOnlyList<PublicClassSlot>, TrialClassPolicyResult)>(
                resolves ? ("Demo Studio", windowSlots, trial ?? TrialClassPolicyResult.Disabled) : (null, [], TrialClassPolicyResult.Disabled));
        }

        public Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<(string?, IReadOnlyList<AvailableSlotDto>)>(("Demo Studio", []));

        public Task<PublicSlotLookup> GetSlotDetailAsync(string tenantSlug, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult(new PublicSlotLookup(null, AlreadyStarted: false));

        public Task<FlowOS.Web.Scheduling.CatalogSchedule> GetCatalogScheduleAsync(FlowOS.Web.Scheduling.CatalogScheduleRequest request, CancellationToken cancellationToken)
            => Task.FromResult(new FlowOS.Web.Scheduling.CatalogSchedule(new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>(), new Dictionary<Guid, FlowOS.Web.Scheduling.CatalogSubjectSchedule>()));

        public Task<StudioNapProfile?> GetStudioNapProfileAsync(string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult(nap);

        public Task<string?> GetStudioFeedSubscribeUrlAsync(
            string tenantSlug, string webhookBaseUrl, CancellationToken cancellationToken)
            => Task.FromResult(subscribeUrl);

        public Task<IReadOnlyList<PublicPractitionerSessionDto>> GetUpcomingClassesByInstructorAsync(
            Guid instructorActorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PublicPractitionerSessionDto>>([]);
    }

    // ── #4086 — the studio mark in the schedule header ──
    //
    // `.cls-studio-avatar` was the ONLY studio mark that existed before #4086 (the front door's hero had
    // none at all, despite its spec asking for one since #3629). It keeps its size, shape and position;
    // what changes is that its contents are now the studio's own logo when it has one.

    [Fact]
    public void NoLogo_HeaderKeepsTheInitialDisc()
    {
        var cut = RenderPageWithNap(new StudioNapProfile("Demo Studio", null, null, null, null), mapsApiKey: null);

        cut.WaitForAssertion(() =>
        {
            // Control: the slot renders, so "no img" is about its contents and not a missing header.
            var avatar = cut.Find(".cls-studio-avatar");
            // Two words, two initials — the page's existing StudioInitials rule, unchanged by #4086.
            Assert.Equal("DS", avatar.TextContent.Trim());
            Assert.Empty(cut.FindAll(".cls-studio-logo"));
        });
    }

    [Fact]
    public void Logo_HeaderShowsTheStudioMark_AtTheMediaRoute()
    {
        var nap = new StudioNapProfile("Demo Studio", null, null, null, null, LogoRef: "t.9f2c.a71b");

        var cut = RenderPageWithNap(nap, mapsApiKey: null);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("/media/t.9f2c.a71b", cut.Find(".cls-studio-logo").GetAttribute("src"));
            // The initials must be GONE, not merely covered — control for the assertion above.
            Assert.Equal(string.Empty, cut.Find(".cls-studio-avatar").TextContent.Trim());
        });
    }

    // #3720's back-edge must survive the mark change: the NAME beside the mark stays the link to the
    // front door, and the mark itself stays decorative.
    [Fact]
    public void Logo_DoesNotDisturbTheBackEdgeToTheFrontDoor()
    {
        var nap = new StudioNapProfile("Demo Studio", null, null, null, null, LogoRef: "t.9f2c.a71b");

        var cut = RenderPageWithNap(nap, mapsApiKey: null);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("/s/demo-studio", cut.Find("a.cls-studio-home").GetAttribute("href"));
            var avatar = cut.Find(".cls-studio-avatar");
            Assert.Equal("true", avatar.GetAttribute("aria-hidden"));
            Assert.Empty(avatar.QuerySelectorAll("a"));
        });
    }

    // ── #5456 — the public studio calendar subscription link ──
    //
    // Read-only, clean-omission: the page never offers to enable a feed on a visitor's behalf, and the
    // link (when present) carries exactly the URL the read returned — never a bare token, never anything
    // practitioner-scoped (structurally impossible: the fake, like the real client, has no practitioner
    // token type in scope for this method at all).

    [Fact]
    public void ActiveFeed_RendersSubscribeLink_WithTheExactUrlTheReadReturned()
    {
        var cut = RenderPageWithSubscribeUrl("https://flowos.in.ua/feeds/ical/AbCdEf123.ics", Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() =>
        {
            var link = cut.FindAll("a.cls-studio-link").FirstOrDefault(a => a.GetAttribute("href") == "https://flowos.in.ua/feeds/ical/AbCdEf123.ics");
            Assert.NotNull(link);
        });
    }

    [Fact]
    public void NoActiveFeed_RendersNoSubscribeLink_AndNoEnablePrompt()
    {
        var cut = RenderPageWithSubscribeUrl(null, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-card")));
        Assert.DoesNotContain(cut.FindAll("a.cls-studio-link"), a => (a.GetAttribute("href") ?? "").Contains("/feeds/ical/", StringComparison.Ordinal));
    }
}
