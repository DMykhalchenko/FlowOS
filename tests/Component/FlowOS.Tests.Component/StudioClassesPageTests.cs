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
using NSubstitute;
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

    private readonly IStudioPublicHomeClient _home = Substitute.For<IStudioPublicHomeClient>();

    private readonly BunitJSModuleInterop _reveal;

    public StudioClassesPageTests()
    {
        Services.AddSingleton(_home);
        _reveal = JSInterop.SetupModule($"./js/reveal.js?v={FlowOS.Web.AssetVersion.Current}");
        _reveal.Mode = JSRuntimeMode.Loose;
    }

    // #13502 (board DeskSpaceClasses) — the desktop photo column shows the space's first gallery photo, as /s/{slug} does; without one it is the empty state.
    [Theory]
    [InlineData("/media/gallery-1")]
    [InlineData(null)]
    public void DesktopPhoto_IsTheFirstGalleryPhoto(string? photo)
    {
        _home.GetAsync("demo-studio", Arg.Any<CancellationToken>()).Returns(new StudioPublicHome(
            "Demo Studio", "demo-studio", null, null, null, null, [], [], [], GalleryImages: photo is null ? [] : [photo, "/media/gallery-2"]));

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            if (photo is null) Assert.NotEmpty(cut.FindAll(".pub-desk-photo-none"));
            else Assert.StartsWith(photo, cut.Find("img.pub-desk-photo-img").GetAttribute("src"));
        });
    }

    private bool _openOnWeek; // set before a render helper: the page is opened by a `?view=week` link

    private IRenderedComponent<StudioClassesPage> RenderPage(params PublicClassSlot[] slots)
    {
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient(slots));
        if (_openOnWeek) NavigateWithQuery("week", null);
        return Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));
    }

    // ── Boards SpaceClasses / SpaceClassesFilter / DeskSpaceClasses / DeskSpaceClassesMonth (#8390, 3/3) ──

    // The head is the shared frame's: the mark, the eyebrow, the name as the way back to the front door, «Поділитися»; the page's own
    // lines are the lede, the address and the links, in the boards' order (route, Google Maps, calendar).
    [Fact]
    public void Header_IsTheFramesHead_ThenTheLedeTheAddressAndTheLinks()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, "https://maps.google.com/?cid=1");
        var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pcr")));
        Assert.Equal("Demo Studio", cut.Find(".pub-desk-name").TextContent.Trim());
        Assert.Contains("Kyiv", cut.Find(".pub-desk-eyebrow").TextContent);
        Assert.False(string.IsNullOrWhiteSpace(cut.Find(".cls-lede").TextContent));
        Assert.Equal("12 Khreshchatyk St", cut.Find(".cls-address").TextContent.Trim());
        Assert.NotNull(cut.Find("button.pub-desk-share").GetAttribute("aria-label"));
        Assert.Contains("google.com/maps/dir", Assert.Single(cut.FindAll(".cls-lede-block a")).GetAttribute("href"));   // D52-K35: the head's one link
        Assert.Equal("https://maps.google.com/?cid=1", Assert.Single(cut.FindAll(".cml-quiet > a.cls-gmaps")).GetAttribute("href"));   // no map: the quiet row
    }

    // #9977 — /s/{slug}/classes describes the SAME business as the front door: one @id (the studio's page with #business), its url is the studio's page and not the classes list, and a movement-body space is a
    // SportsActivityLocation; the map link has lost its tracking parameters.
    [Fact]
    public void TheBusinessMarkup_IsTheSameEntityAsTheFrontDoors()
    {
        var nap = new StudioNapProfile(
            "Demo Studio", "12 Khreshchatyk St", "Kyiv", null, "https://maps.google.com/?cid=1&utm_source=ig",
            Business: new FlowOS.Web.SEO.StudioBusinessFacts("cover-ref", 50.4501, 30.5234, ["https://t.me/demo"], IsSportsActivityLocation: true));
        var cut = RenderPageWithHeadAndNap(nap, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        JsonElement? found = null;
        cut.WaitForAssertion(() =>
        {
            found = cut.FindAll("script[type='application/ld+json']")
                .Select(script => (JsonElement?)JsonElement.Parse(script.TextContent))
                .FirstOrDefault(doc => doc!.Value.GetProperty("@type").GetString() is "LocalBusiness" or "SportsActivityLocation");
            Assert.NotNull(found);
        });
        var business = found!.Value;

        Assert.Equal("SportsActivityLocation", business.GetProperty("@type").GetString());
        Assert.EndsWith("#business", business.GetProperty("@id").GetString());
        Assert.EndsWith("/s/" + business.GetProperty("@id").GetString()!.Split("/s/")[1].Split('#')[0], business.GetProperty("url").GetString());
        Assert.DoesNotContain("/classes", business.GetProperty("url").GetString());
        Assert.EndsWith("/media/cover-ref", business.GetProperty("image").GetString());
        Assert.Equal("https://maps.google.com/?cid=1", business.GetProperty("hasMap").GetString());
    }

    // #9977 — the classes themselves, where a crawler may read them: an ItemList of Event for the next 14 days, organised by the business's own @id (the booking page, where the Event used to live, is Disallowed). The class
    // beyond the window is the control: one ItemList, one event. A teacher withheld from markup is not named as performer.
    [Fact]
    public void TheClassesPage_EmitsAnItemListOfEvent_ForTheNext14Days_OrganisedByTheBusinessId()
    {
        var inWindow = Slot(OpenId, 10, 3, PublicClassStatus.Open, priceKopecks: 40_000) with { InstructorName = "Ada Lovelace", InstructorNameableInMarkup = false };
        var beyond = Slot(Guid.NewGuid(), 10, 3, PublicClassStatus.Open) with { StartUtc = inWindow.StartUtc.AddDays(30), EndUtc = inWindow.StartUtc.AddDays(30).AddHours(1) };
        var cut = RenderPageWithHeadAndNap(new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, null), inWindow, beyond);

        JsonElement? found = null;
        cut.WaitForAssertion(() =>
        {
            found = cut.FindAll("script[type='application/ld+json']")
                .Select(script => (JsonElement?)JsonElement.Parse(script.TextContent))
                .FirstOrDefault(doc => doc!.Value.TryGetProperty("itemListElement", out var list) && list.GetArrayLength() > 0
                    && list[0].TryGetProperty("url", out _));
            Assert.NotNull(found);
        });

        // DEC-413 item 1 — a list of classes: the item names the class and leads to the space's public classes page, never to the closed booking address; no Event, no performer.
        var items = found!.Value.GetProperty("itemListElement").EnumerateArray().ToList();
        var item = Assert.Single(items);
        Assert.EndsWith("/s/demo-studio/classes", item.GetProperty("url").GetString());
        Assert.False(item.TryGetProperty("item", out _));
        Assert.DoesNotContain("/book/", item.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("\"Event\"", found.Value.GetRawText(), StringComparison.Ordinal);
    }

    // #9977 — the first class, named as the page names it, is one Offer in the page's structured data — only when the trial policy is on, i.e. exactly when the page shows it. Free is a price of 0; a discounted one carries
    // its price. The same page with the policy off is the control: no such Offer.
    [Theory]
    [InlineData(true, "Free", null, "0.00", "")]
    [InlineData(true, "Discounted", 20_000L, "200.00", "200")]
    public void TheClassesPage_NamesTheFirstClassAsAnOffer_WhenTheTrialPolicyIsOn(bool enabled, string mode, long? discounted, string price, string nameFragment)
    {
        var trial = new TrialClassPolicyResult(enabled, Enum.Parse<TrialPricingMode>(mode), discounted);
        var cut = RenderPageWithHeadNapAndTrial(null, trial, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        JsonElement? found = null;
        cut.WaitForAssertion(() =>
        {
            found = cut.FindAll("script[type='application/ld+json']")
                .Select(script => (JsonElement?)JsonElement.Parse(script.TextContent))
                .FirstOrDefault(doc => doc!.Value.TryGetProperty("makesOffer", out _));
            Assert.NotNull(found);
        });

        // DEC-413 item 2 — the offer belongs to the space: makesOffer on the business @id.
        Assert.EndsWith("/s/demo-studio#business", found!.Value.GetProperty("@id").GetString());
        var offer = found.Value.GetProperty("makesOffer")[0];
        // The name is the page's own wording (a resource, so its language is the test culture's); the discounted one carries its price in the words.
        Assert.False(string.IsNullOrWhiteSpace(offer.GetProperty("name").GetString()));
        Assert.Contains(nameFragment, offer.GetProperty("name").GetString());
        Assert.Equal(price, offer.GetProperty("price").GetString());
        Assert.Equal("UAH", offer.GetProperty("priceCurrency").GetString());
    }

    [Fact]
    public void TheClassesPage_NamesNoFirstClassOffer_WhenTheTrialPolicyIsOff()
    {
        var cut = RenderPageWithHeadNapAndTrial(null, TrialClassPolicyResult.Disabled, Slot(OpenId, 10, 3, PublicClassStatus.Open, priceKopecks: 40_000));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("script[type='application/ld+json']")));
        var offerLists = cut.FindAll("script[type='application/ld+json']")
            .Select(script => JsonElement.Parse(script.TextContent))
            .Where(doc => doc.TryGetProperty("makesOffer", out _));

        Assert.Empty(offerLists);
    }

    // #9250 — board SpaceClasses: the first-class note is a non-interactive element in the lede block (the title row on a phone), and the
    // route link is the one marked for the address row.
    [Fact]
    public void FirstClassNote_IsAnInfoElementInTheLedeBlock_AndTheRouteLinkIsMarked()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, "https://maps.google.com/?cid=1");
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient(
            [Slot(OpenId, 10, 3, PublicClassStatus.Open)], nap: nap,
            trial: new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null)));
        var cut = Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-lede-block > p.cls-trial-line")));
        Assert.Empty(cut.FindAll(".cls-trial-line a, .cls-trial-line button"));
        Assert.Single(cut.FindAll("a.cls-directions"));
        Assert.Contains("google.com/maps/dir", cut.Find("a.cls-directions").GetAttribute("href"));
    }

    // The map is under the days on both boards, not above the filters.
    [Fact]
    public void Map_SitsUnderTheDays()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, null);
        var cut = RenderPageWithNap(nap, "test-browser-key", Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-shell > .cls-map")));
        Assert.Empty(cut.FindAll(".cml-quiet"));   // nothing of the space's own to lead to: no row, no line
    }

    // D52-K35 (4): with a map, Google Maps stands under it and not in the row under the schedule.
    [Fact]
    public void GoogleMaps_StandsUnderTheMap_Once()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, "https://maps.google.com/?cid=1");
        var cut = RenderPageWithNap(nap, "test-browser-key", Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-map + .cls-map-foot > a.cls-gmaps")));
        Assert.Single(cut.FindAll("a.cls-gmaps"));
        Assert.Empty(cut.FindAll(".cml-quiet"));
    }

    // The first-class chip is under the header in the list and beside the period in the week and the month — one chip in each, never two.
    [Fact]
    public void TrialChip_MovesBesideThePeriod_InTheWeekAndTheMonth()
    {
        var cut = RenderPageWithTrial(
            new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null),
            SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        // Both are in the DOM and CSS shows one: the list's chip below 1024px, the period's chip (week, then month) from 1024px.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-lede-block .cls-trial-line")));
        Assert.Single(cut.FindAll(".cls-period-nav .cls-trial-line"));   // the week is the default view

        SwitchTo(cut, 1);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-period-nav .cls-trial-line")));
        Assert.Single(cut.FindAll(".cls-lede-block .cls-trial-line"));
        Assert.Equal(2, cut.FindAll(".cls-trial-line").Count);
    }

    // The month's chosen-day rows are the wide row (DeskSpaceClassesMonth): the hall joins the person under the title and the seats get
    // a column of their own. The list's rows stay the phone shape.
    [Fact]
    public void MonthPanel_DrawsTheWideRow_TheAgendaDoesNot()
    {
        var slot = SlotToday(OpenId, 10, 3, PublicClassStatus.Open) with { InstructorName = "Ada Lovelace", HallName = "Light hall" };
        var cut = RenderPage(slot);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--agenda .pcr")));
        Assert.Empty(cut.FindAll(".cls-view--agenda .pcr--wide"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-panel .pcr--wide")));
        Assert.Equal("Ada Lovelace · Light hall", cut.Find(".cls-month-panel .pcr-who--desk").TextContent);
        // #13724 — the phone's line (SpaceClassesMonth) carries the seats, the desktop's the hall; CSS shows one of the two.
        Assert.Matches(@"^Ada Lovelace · 7 \w+$", cut.Find(".cls-month-panel .pcr-who--phone").TextContent);
        Assert.Equal("Ada Lovelace", cut.Find(".cls-month-panel .pcr-who--phone .prs-person").TextContent);   // D52-K34: only the name can be cut
        Assert.Contains("7", cut.Find(".cls-month-panel .pcr-seats").TextContent);
    }

    // #12660 (boards SpaceClasses, DeskSpaceClasses) — a class's own first class (#7424) is drawn under its price in the list and on its week card, at the figure the booking
    // page offers; a class that offers nothing keeps the studio's mark (the policy), and with neither there is no mark.
    private static PublicClassSlot FirstClassSlot(string offerKind = "None", byte percent = 0, long price = 50_000) =>
        SlotToday(OpenId, 10, 3, PublicClassStatus.Open, priceKopecks: price) with { Discipline = "yoga", TrialOfferKind = offerKind, TrialOfferPercent = percent };

    [Theory]
    [InlineData("Free", 0, 50_000L, "first — free")]
    [InlineData("Percent", 20, 50_000L, "first — 400\u00A0₴")]
    [InlineData("Percent", 50, 50_001L, "first — 250.01\u00A0₴")]
    public void AClassWithItsOwnFirstClass_ShowsItUnderThePrice_InTheListAndOnTheWeekCard_WithTheStudioPolicyOff(string kind, int percent, long price, string expected)
    {
        _openOnWeek = true;
        var cut = RenderPageWithTrial(TrialClassPolicyResult.Disabled, FirstClassSlot(kind, (byte)percent, price));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--agenda .pcr")));
        Assert.Equal(expected, Assert.Single(cut.FindAll(".cls-view--agenda .pcr .pcr-trial")).TextContent.Trim());
        Assert.Contains(cut.FindAll(".cls-week-row .cls-week-seats"), e => e.TextContent.Trim() == expected);
    }

    [Fact]
    public void AClassThatOffersNothing_KeepsTheStudioMark()
    {
        var cut = RenderPageWithTrial(new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null), FirstClassSlot());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--agenda .pcr")));
        Assert.Equal("first — free", Assert.Single(cut.FindAll(".cls-view--agenda .pcr .pcr-trial")).TextContent.Trim());
        Assert.Single(cut.FindAll(".cls-lede-block .cls-trial-line"));
    }

    [Fact]
    public void AClassThatOffersNothing_UnderADisabledStudioPolicy_ShowsNoMark()
    {
        _openOnWeek = true;
        var cut = RenderPageWithTrial(TrialClassPolicyResult.Disabled, FirstClassSlot());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--agenda .pcr")));
        Assert.Empty(cut.FindAll(".pcr-trial"));
        Assert.DoesNotContain(cut.FindAll(".cls-week-row .cls-week-seats"), e => e.TextContent.Contains("first"));
    }

    [Fact]
    public void TheClassesOwnFirstClass_WinsOverTheStudioPolicy()
    {
        var cut = RenderPageWithTrial(new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null), FirstClassSlot("Percent", 20));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--agenda .pcr")));
        Assert.Equal("first — 400\u00A0₴", Assert.Single(cut.FindAll(".cls-view--agenda .pcr .pcr-trial")).TextContent.Trim());
    }

    [Fact]
    public void NoFirstClassMark_OnAFreeClass_OrAnIndividualOne()
    {
        var free = FirstClassSlot("Free", price: 0);
        var individual = FirstClassSlot("Free") with { EventType = "Individual", Id = Guid.NewGuid() };
        var cut = RenderPageWithTrial(new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null), free, individual);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cls-view--agenda .pcr").Count));
        Assert.Empty(cut.FindAll(".pcr-trial"));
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

    // #11449 — classes of one start (the source answers a tie in any order) keep one order in a day's list: the id last.
    [Fact]
    public void ClassesOfOneStart_AreListedByTheirId_WhateverOrderTheSourceGaveThem()
    {
        var template = Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open);
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).Order().ToArray();
        var slots = ids.Select((id, rank) => template with { Id = id, Title = $"T{rank}" }).Reverse().ToArray();

        var cut = RenderPage(slots);

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".pcr").Count));
        Assert.Equal(["T0", "T1", "T2", "T3"], cut.FindAll(".pcr").Select(r => r.QuerySelector(".pcr-class")!.TextContent.Trim()));
    }

    // DEC-331 (K2, #7607): /s/{slug}/classes carries no GTM event marker — the storefront view is not a tag event any more.
    [Fact]
    public void TheShell_CarriesNoGtmEventMarker()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-shell")))
        ;
        Assert.Empty(cut.FindAll("[data-track-event]"));
    }

    [Fact]
    public void FewPlacesLeft_JoinTheTeacherLine_AndStillBook()
    {
        var cut = RenderPage(Slot(FillingId, capacity: 10, booked: 9, PublicClassStatus.Open) with { InstructorName = "Ada Lovelace" }); // 1 left

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr")));
        Assert.Equal("Ada Lovelace · 1 spot", cut.Find(".pcr-who").TextContent);   // the sheet's rule: places join the name when few
        Assert.Empty(cut.FindAll(".pcr-who--full"));
        Assert.Contains(cut.FindAll("a.pcr-chip"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{FillingId}");
    }

    [Fact]
    public void ManyPlacesLeft_AreNotStated()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open) with { InstructorName = "Ada Lovelace" }); // 7 left

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr")));
        Assert.Equal("Ada Lovelace", cut.Find(".pcr-who").TextContent);
    }

    [Fact]
    public void Full_ReadsFull_AndLeadsToTheQueueThroughTheBookRoute()
    {
        var cut = RenderPage(Slot(FullId, capacity: 10, booked: 10, PublicClassStatus.Open)); // 0 left

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr-who--full")));
        Assert.Equal("Full", cut.Find(".pcr-who--full").TextContent);
        // Full still links to the book route — the booking page owns the waitlist branch.
        var queue = cut.Find("a.pcr-chip--queue");
        Assert.Equal("Join waitlist", queue.TextContent);
        Assert.Equal($"/s/demo-studio/book/{FullId}", queue.GetAttribute("href"));
    }

    [Fact]
    public void IndividualSession_Open_KeepsTheBookLink_AndStatesNoPlaces()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 1, booked: 0, PublicClassStatus.Open) with { EventType = "Individual" });

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr")));
        Assert.Empty(cut.FindAll(".pcr-who"));                                  // one seat: no «1 spot», no «Full»
        Assert.Contains(cut.FindAll("a.pcr-chip"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{OpenId}");
    }

    [Fact]
    public void IndividualSession_Taken_ReadsTaken_AndWithholdsTheBookLink()
    {
        var cut = RenderPage(Slot(FullId, capacity: 1, booked: 1, PublicClassStatus.Open) with { EventType = "Individual" });

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr-chip--inert")));
        Assert.Equal("Taken", cut.Find(".pcr-chip--inert").TextContent);       // a taken individual seat has no queue to join
        Assert.Empty(cut.FindAll("a.pcr-chip"));
    }

    [Fact]
    public void Cancelled_IsInert_NoBookLink()
    {
        var cut = RenderPage(Slot(CancelledId, capacity: 10, booked: 2, PublicClassStatus.Cancelled));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr--cancelled")));
        Assert.Equal("Cancelled", cut.Find(".pcr-chip--inert").TextContent);
        Assert.Empty(cut.FindAll("a.pcr-chip"));                                // inert — no book affordance
    }

    // D52-K32 (#13763) — a class that has started is in no view. The one still to come is the control: the views do draw.
    [Theory]
    [InlineData("week", ".cls-week-row")]
    [InlineData("month", ".cls-month-line")]
    [InlineData("month", ".cls-month-panel .pcr")]
    [InlineData("month", ".cls-view--agenda .pcr")]
    public void AStartedClass_IsDrawnInNoView_TheOneStillToComeIs(string view, string mark)
    {
        PinClock(new DateTime(2027, 1, 13, 12, 0, 0)); // a Wednesday
        var cut = RenderAt(view, At(OpenId, new DateTime(2027, 1, 13, 9, 0, 0)), At(FillingId, new DateTime(2027, 1, 11, 9, 0, 0)), At(FullId, new DateTime(2027, 1, 13, 18, 0, 0)));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(mark)));
        Assert.Contains("Class 18", cut.Markup);
        Assert.DoesNotContain("Class 09", cut.Markup);
        Assert.DoesNotContain("Booking closed", cut.Markup);
    }

    [Fact]
    public void AStartedClass_IsNotCountedByTheFilter()
    {
        PinClock(new DateTime(2027, 1, 13, 12, 0, 0));
        var gone = At(OpenId, new DateTime(2027, 1, 13, 9, 0, 0)) with { InstructorId = Guid.NewGuid(), InstructorName = "Past Teacher" };
        var ahead = At(FullId, new DateTime(2027, 1, 13, 18, 0, 0)) with { InstructorId = Guid.NewGuid(), InstructorName = "Next Teacher" };
        var cut = RenderAt("month", gone, ahead);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-line")));
        Assert.DoesNotContain("Past Teacher", cut.Markup);
    }

    [Theory]
    [InlineData("week", ".cls-week-daynum--past", 2)]    // Monday and Tuesday
    [InlineData("month", ".cls-month-num--past", 12)]    // 1–12 January; December's tail is muted already
    public void PastDays_ArePale_AndTodayIsNot(string view, string past, int days)
    {
        PinClock(new DateTime(2027, 1, 13, 12, 0, 0));
        var cut = RenderAt(view, At(FullId, new DateTime(2027, 1, 13, 18, 0, 0)));

        cut.WaitForAssertion(() => Assert.Equal(days, cut.FindAll(past).Count));
    }

    [Theory]
    [InlineData("week")]
    [InlineData("month")]
    public void TheWayBack_IsClosedInTheCurrentPeriod_AndOpenInTheNext(string view)
    {
        PinClock(new DateTime(2027, 1, 13, 12, 0, 0));
        var cut = RenderAt(view, At(FullId, new DateTime(2027, 1, 13, 18, 0, 0)));

        cut.WaitForAssertion(() => Assert.True(cut.FindAll(".cls-page-btn")[0].HasAttribute("disabled")));
        cut.FindAll(".cls-page-btn")[1].Click();
        cut.WaitForAssertion(() => Assert.False(cut.FindAll(".cls-page-btn")[0].HasAttribute("disabled")));
        cut.FindAll(".cls-page-btn")[0].Click();
        cut.WaitForAssertion(() => Assert.True(cut.FindAll(".cls-page-btn")[0].HasAttribute("disabled")));
    }

    // D52-K33 — today has nothing left: the page says so, and one press opens the nearest day that has a class.
    [Theory]
    [InlineData(13, 14, "tomorrow, 12:00", "January 2027")]
    [InlineData(13, 20, "20 January, 12:00", "January 2027")]
    [InlineData(31, 32, "tomorrow, 12:00", "February 2027")] // the last evening of a month: the key turns the month
    public void NothingLeftToday_OneKeyOpensTheNearestDay(int today, int next, string when, string month)
    {
        PinClock(new DateTime(2027, 1, today, 21, 0, 0));
        var cut = RenderAt("month", At(OpenId, new DateTime(2027, 1, today, 9, 0, 0)), At(FullId, new DateTime(2027, 1, 1, 12, 0, 0).AddDays(next - 1)));

        cut.WaitForAssertion(() => Assert.Equal("No more classes today.", cut.Find(".cls-day-none").TextContent));
        Assert.Empty(cut.FindAll(".cls-book-hint"));
        Assert.Contains(when, cut.Find(".cls-nearest").TextContent);
        cut.Find(".cls-nearest").Click();

        cut.WaitForAssertion(() => Assert.Equal($"/s/demo-studio/book/{FullId}", cut.Find(".cls-month-panel a.pcr-chip").GetAttribute("href")));
        Assert.Equal(month, cut.Find(".cls-period-label").TextContent.Trim());
        Assert.Single(cut.FindAll(".cls-book-hint"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheNearestDay_IsNeverACancelledClass(bool anOpenOneFollows)
    {
        PinClock(new DateTime(2027, 1, 13, 21, 0, 0));
        var cancelled = At(CancelledId, new DateTime(2027, 1, 14, 18, 0, 0)) with { Status = PublicClassStatus.Cancelled };
        var cut = anOpenOneFollows ? RenderAt("month", cancelled, At(OpenId, new DateTime(2027, 1, 20, 12, 0, 0))) : RenderAt("month", cancelled);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-day-none")));
        if (anOpenOneFollows) Assert.Contains("20 January, 12:00", cut.Find(".cls-nearest").TextContent);
        else Assert.Empty(cut.FindAll(".cls-nearest"));
    }

    [Fact]
    public void AnotherMonth_SaysToChooseADay_UntilOneIsChosen()
    {
        PinClock(new DateTime(2027, 1, 13, 12, 0, 0));
        var cut = RenderAt("month", At(OpenId, new DateTime(2027, 1, 13, 18, 0, 0)), At(FullId, new DateTime(2027, 2, 10, 18, 0, 0)));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-panel")));
        Assert.Empty(cut.FindAll(".cls-pick"));

        cut.FindAll(".cls-page-btn")[1].Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-pick")));
        cut.Find(".cls-month-cell:not([disabled])").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-panel .pcr")));
        Assert.Empty(cut.FindAll(".cls-pick"));
    }

    [Fact]
    public void AMonthWithClassesOnlyInTheNextOne_SaysItIsEmpty()
    {
        PinClock(new DateTime(2027, 1, 13, 12, 0, 0));
        var cut = RenderAt("month", At(OpenId, new DateTime(2027, 1, 13, 18, 0, 0)), At(FullId, new DateTime(2027, 3, 3, 18, 0, 0)));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-panel")));

        cut.FindAll(".cls-page-btn")[1].Click(); // February's grid ends on 14 March, its own days have no class
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--month .cls-empty")));
    }

    [Fact]
    public void AMonthWithClassesOnlyInTheNextOne_DoesNotBlameTheFilter()
    {
        PinClock(new DateTime(2027, 1, 13, 12, 0, 0));
        PublicClassSlot By(Guid id, string name, DateTime start) => At(id, start) with { InstructorId = id, InstructorName = name };
        var cut = RenderAt("month", By(OpenId, "Ada Lovelace", new DateTime(2027, 1, 13, 18, 0, 0)), By(FullId, "Grace Hopper", new DateTime(2027, 3, 3, 18, 0, 0)),
            By(FillingId, "Grace Hopper", new DateTime(2027, 1, 14, 18, 0, 0)));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cfc-chip")));
        cut.Find(".cfc-chip").Click();
        cut.FindAll(".cfc-values--wide .cfc-value").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();

        cut.FindAll(".cls-page-btn")[1].Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--month .cls-empty-msg")));
        Assert.Empty(cut.FindAll(".cls-empty--filter"));
        cut.Find(".cfc-chip").Click();
        Assert.Contains("Grace Hopper 0", Values(cut, "wide")); // the class of 3 March is not February's
    }

    [Theory]
    [InlineData(1, 7)]   // January 2027 ends on a Sunday in the fifth week
    [InlineData(2, 14)]  // February 2027 is exactly four weeks
    [InlineData(5, 0)]   // May 2027 needs all six
    public void AWeekOfTheNextMonthAlone_IsMarkedForThePhone(int month, int spare)
    {
        PinClock(new DateTime(2027, month, 1, 0, 30, 0));
        var cut = RenderAt("month", At(FullId, new DateTime(2027, month, 3, 18, 0, 0)));

        cut.WaitForAssertion(() => Assert.Equal(42, cut.FindAll(".cls-month-cell").Count));
        Assert.Equal(spare, cut.FindAll(".cls-month-cell--spare").Count);
    }

    [Fact]
    public void AWeekOfTheNextMonthAlone_StaysWhenNoEarlierDayHasAClass()
    {
        PinClock(new DateTime(2027, 1, 29, 21, 0, 0));
        var cut = RenderAt("month", At(FullId, new DateTime(2027, 2, 3, 18, 0, 0))); // the grid's sixth week

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-line")));
        Assert.Empty(cut.FindAll(".cls-month-cell--spare"));
    }

    // The day the page opens with moves nothing; a pressed day brings its classes into view.
    [Fact]
    public void APressedDay_IsBroughtIntoView_TheOpeningDayIsNot()
    {
        PinClock(new DateTime(2027, 1, 13, 12, 0, 0));
        var cut = RenderAt("month", At(OpenId, new DateTime(2027, 1, 13, 18, 0, 0)), At(FullId, new DateTime(2027, 1, 20, 18, 0, 0)));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-panel")));
        Assert.DoesNotContain(_reveal.Invocations, i => i.Identifier == "bringIntoView");

        cut.FindAll(".cls-month-cell:not([disabled])")[1].Click();
        cut.WaitForAssertion(() => Assert.Single(_reveal.Invocations, i => i.Identifier == "bringIntoView"));
    }

    private FlowOS.Web.Scheduling.StudioTime _pinned = StudioClock;

    private void PinClock(DateTime studioNow)
    {
        var clock = new FixedClock(StudioClock.FromWallClock(studioNow));
        _pinned = new FlowOS.Web.Scheduling.StudioTime(new ConfigurationBuilder().Build(), clock);
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(_pinned);
    }

    private PublicClassSlot At(Guid id, DateTime studioStart)
    {
        var start = _pinned.FromWallClock(studioStart);
        return new(id, $"Class {studioStart:HH}", start, start.AddHours(1), 10, 3, PublicClassStatus.Open, 50_000);
    }

    private IRenderedComponent<StudioClassesPage> RenderAt(string view, params PublicClassSlot[] slots)
    {
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient(slots));
        NavigateWithQuery(view, null);
        return Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));
    }

    [Fact]
    public void NotYetStarted_KeepsTheBookLink()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.pcr-chip")));
        Assert.DoesNotContain("Booking closed", cut.Markup);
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

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pcr").Count));
        // The schedule stays informational: a full class still says so...
        Assert.Single(cut.FindAll(".pcr-who--full"));
        // ...but no row, in any state, offers a book affordance the server would refuse.
        Assert.Empty(cut.FindAll("a.pcr-chip"));
        Assert.Equal(2, cut.FindAll(".pcr-chip--inert").Count);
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

    [Fact]
    public void BookingGateOpen_BookLinksRenderAsBefore()
    {
        var nap = new StudioNapProfile("Demo Studio", null, null, null, null);

        var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.pcr-chip")));
        Assert.Empty(cut.FindAll(".cls-booking-opens-at"));
    }

    // ── #3391: the price the visitor needs BEFORE opening the booking flow ──

    [Fact]
    public void PricedSlot_ShowsTheAmountOnThePill()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: 88_800));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.pcr-chip")));
        Assert.Equal("888\u00A0₴", cut.Find("a.pcr-chip").TextContent);
    }

    [Fact]
    public void ZeroPrice_ReadsAsFree()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: 0));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.pcr-chip")));
        Assert.Equal("free", cut.Find("a.pcr-chip").TextContent);
        Assert.DoesNotContain("₴", cut.Markup);
    }

    [Fact]
    public void NoPriceAtAll_ReadsAsFree_NotAsABlank()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: null));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.pcr-chip")));
        Assert.Equal("free", cut.Find("a.pcr-chip").TextContent);              // #3391 — never blank, an unpriced slot books with no payment
    }

    // #8390 — the agenda draws moment rows (PublicClassRow, DEC-190 D1), not cards: what the card carried and the row does not
    // is pinned here, so a later change does not quietly bring it back.
    [Fact]
    public void Row_CarriesNoCover_NoBlurb_AndNoTeacherFace()
    {
        var plain = Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, imageUrl: "/media/cover-ref", description: "A gentle flow.");
        var slot = plain with { InstructorName = "Ada Lovelace", TeacherAvatarRef = "face-ref" };
        var cut = RenderPage(slot);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr")));
        var row = cut.Find(".pcr");
        Assert.Empty(row.QuerySelectorAll("img"));
        Assert.DoesNotContain("A gentle flow.", row.TextContent);
        Assert.Equal("Ada Lovelace", cut.Find(".pcr-who").TextContent);          // the person is text under the title
    }

    [Fact]
    public void CancelledSlot_ShowsNoPrice_ThereIsNothingToBuy()
    {
        var cut = RenderPage(Slot(CancelledId, capacity: 10, booked: 2, PublicClassStatus.Cancelled, priceKopecks: 88_800));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr--cancelled")));
        Assert.DoesNotContain("₴", cut.Find(".pcr-chip").TextContent);
    }

    [Fact]
    public void NoTeacher_RendersNoByline()
    {
        var cut = RenderPage(Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr")));
        Assert.Empty(cut.FindAll(".pcr-who"));
    }

    // ── #4903 / relocated to list level by #5594 (owner ruling 2026-09-14): the trial-offer mark ──

    private IRenderedComponent<StudioClassesPage> RenderPageWithTrial(TrialClassPolicyResult trial, params PublicClassSlot[] slots)
    {
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient(slots, trial: trial));
        if (_openOnWeek) NavigateWithQuery("week", null);
        return Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));
    }

    [Fact]
    public void FreePolicyEnabled_ShowsOneTrialLineAboveTheSchedule_NotOnTheCard()
    {
        var cut = RenderPageWithTrial(
            new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null),
            Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: 88_800));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-lede-block .cls-trial-line")));
        Assert.Contains("First class free", cut.Markup);
        // The line sits outside the card entirely, not inside its footer (canon § Trial offer mark).
        Assert.Empty(cut.Find(".pcr").QuerySelectorAll(".cls-trial-line"));
    }

    [Fact]
    public void DiscountedPolicyEnabled_ShowsOneTrialLineWithThePrice()
    {
        var cut = RenderPageWithTrial(
            new TrialClassPolicyResult(Enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks: 20_000),
            Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: 88_800));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-lede-block .cls-trial-line")));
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

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-lede-block .cls-trial-line")));
    }

    [Fact]
    public void PolicyDisabled_ShowsNoTrialLine()
    {
        var cut = RenderPageWithTrial(
            TrialClassPolicyResult.Disabled,
            Slot(OpenId, capacity: 10, booked: 3, PublicClassStatus.Open, priceKopecks: 88_800));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr a.pcr-chip")));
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

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr--cancelled")));
        Assert.Single(cut.FindAll(".cls-lede-block .cls-trial-line"));
    }

    // ── #3963: the same price, in the field a crawler reads ──
    //
    // The card above is only half the surface. These assert the JSON-LD the head emits, which is where the
    // page had been telling a human the price and a crawler nothing. <HeadContent> reaches the markup only
    // alongside a <HeadOutlet> (the technique PractitionerDirectoryPageTests uses for its meta assertions).

    private IRenderedComponent<IComponent> RenderPageWithHead(params PublicClassSlot[] slots) => RenderPageWithHeadAndNap(null, slots);

    private IRenderedComponent<IComponent> RenderPageWithHeadAndNap(StudioNapProfile? nap, params PublicClassSlot[] slots) => RenderPageWithHeadNapAndTrial(nap, null, slots);

    private IRenderedComponent<IComponent> RenderPageWithHeadNapAndTrial(StudioNapProfile? nap, TrialClassPolicyResult? trial, params PublicClassSlot[] slots)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient(slots, nap: nap, trial: trial));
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
            var doc = JsonElement.Parse(script.TextContent);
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

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr--cancelled")));
        Assert.Null(ServiceList(cut));
    }

    [Fact]
    public void EmptyWindow_ShowsMessageWithAction_NotABlankList()
    {
        var cut = RenderPage(); // no slots

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--agenda .cls-empty")));
        Assert.Single(cut.FindAll(".cls-view--agenda .cls-empty-action"));      // the one relevant next action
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
        // In the last two minutes of the day «now + 2 min» is tomorrow (on a Sunday, next week: the CI run of #13643 at 23:59 Kyiv), so it stops at the day's end.
        var soon = studioNow.AddMinutes(2);
        var lastOfDay = studioNow.Date.AddDays(1).AddSeconds(-1);
        var startStudio = nine > studioNow ? nine : soon < lastOfDay ? soon : lastOfDay;
        var start = StudioClock.FromWallClock(startStudio);
        return new(id, $"Class {id.ToString()[..4]}", start, start.AddHours(1), capacity, booked, status, priceKopecks);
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

    // Clicks a switcher segment (0 = Week, 1 = Month) and waits for the view to render.
    private static void SwitchTo(IRenderedComponent<StudioClassesPage> cut, int index)
    {
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-switcher button.seg-item")));
        cut.FindAll(".cls-switcher button.seg-item")[index].Click();
    }

    // D52-K29 (owner 29.12, #13725): the full schedule opens on the month with today chosen and today's classes under the grid. The list stays in
    // the HTML for the phone's first tab and a crawler; the week is in the DOM only once chosen.
    [Fact]
    public void ThePage_OpensOnTheMonth_WithTodayChosen()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-panel .pcr")));
        Assert.Equal("month", cut.Find(".cls-shell").GetAttribute("data-view"));
        Assert.Equal(StudioNow.Day.ToString(), cut.Find(".cls-month-cell--selected .cls-month-num--today").TextContent.Trim());
        Assert.Equal("Today", cut.Find(".cls-month-panel .cls-day-label").TextContent.Trim());
        Assert.NotEmpty(cut.FindAll(".cls-view--agenda .pcr"));
        Assert.Empty(cut.FindAll(".cls-view--week"));
    }

    // The month has classes and today has none: the chosen day says so instead of standing empty.
    [Fact]
    public void TodayWithNoClass_IsChosenAllTheSame_AndSaysThereAreNone()
    {
        PinClock(new DateTime(2027, 1, 13, 12, 0, 0));
        var cut = RenderAt("month", At(OpenId, new DateTime(2027, 1, 20, 9, 0, 0)));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-panel .cls-day-none")));
        Assert.Single(cut.FindAll(".cls-month-cell--selected .cls-month-num--today"));
        Assert.Empty(cut.FindAll(".cls-month-panel .pcr"));
    }

    [Fact]
    public void AnotherMonth_WaitsForAPress_AndTodaysMonthChoosesTodayAgain()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-panel")));

        cut.FindAll(".cls-page-btn")[1].Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cls-month-panel")));

        cut.FindAll(".cls-page-btn")[0].Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-panel .pcr")));
    }

    // #13364 — a link may open the month: `?view=month` (and `?month=yyyy-MM`), `?view=week` the week.
    private IRenderedComponent<StudioClassesPage> RenderWithQuery(string? view, string? month)
    {
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient([SlotToday(OpenId, 10, 3, PublicClassStatus.Open)]));
        NavigateWithQuery(view, month);
        return Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));
    }

    private void NavigateWithQuery(string? view, string? month)
    {
        var parts = new List<string> { "utm_source=ig" };
        if (view is not null) parts.Add("view=" + Uri.EscapeDataString(view));
        if (month is not null) parts.Add("month=" + Uri.EscapeDataString(month));
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/s/demo-studio/classes?" + string.Join('&', parts));
    }

    private string MonthName(DateOnly month) => month.ToString("MMMM yyyy");

    [Fact]
    public void ViewQuery_Month_OpensTheMonthView_OnTheCurrentMonth()
    {
        var cut = RenderWithQuery("month", null);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-month-grid")));
        Assert.Equal("month", cut.Find(".cls-shell").GetAttribute("data-view"));
        Assert.Equal(MonthName(new DateOnly(StudioNow.Year, StudioNow.Month, 1)), cut.Find(".cls-period-label").TextContent.Trim());
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("")]
    [InlineData(null)]
    public void ViewQuery_Unknown_OpensTheMonth(string? view)
    {
        var cut = RenderWithQuery(view, null);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-month-grid")));
        Assert.Equal("month", cut.Find(".cls-shell").GetAttribute("data-view"));
    }

    [Theory]
    [InlineData("week", null)]
    [InlineData("WEEK", "2999-12")] // a month under the week is ignored
    public void ViewQuery_Week_OpensTheWeek(string view, string? month)
    {
        var cut = RenderWithQuery(view, month);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-week-grid")));
        Assert.Equal("week", cut.Find(".cls-shell").GetAttribute("data-view"));
        Assert.Empty(cut.FindAll(".cls-month-grid"));
    }

    [Fact]
    public void MonthQuery_NamesTheMonth_WithinTheWindow()
    {
        var target = new DateOnly(StudioNow.Year, StudioNow.Month, 1).AddMonths(3);
        var cut = RenderWithQuery("month", target.ToString("yyyy-MM"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-period-label")));
        Assert.Equal(MonthName(target), cut.Find(".cls-period-label").TextContent.Trim());
    }

    [Theory]
    [InlineData("2001-01", 0)]
    [InlineData("2999-12", 12)]
    public void MonthQuery_PastOrFarFuture_IsClampedToTheWindow(string month, int monthsAhead)
    {
        var cut = RenderWithQuery("month", month);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-period-label")));
        Assert.Equal(MonthName(new DateOnly(StudioNow.Year, StudioNow.Month, 1).AddMonths(monthsAhead)), cut.Find(".cls-period-label").TextContent.Trim());
    }

    [Fact]
    public void MonthQuery_WithoutAView_OpensTheMonth()
    {
        var target = new DateOnly(StudioNow.Year, StudioNow.Month, 1).AddMonths(1);
        var cut = RenderWithQuery(null, target.ToString("yyyy-MM"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-period-label")));
        Assert.Equal("month", cut.Find(".cls-shell").GetAttribute("data-view"));
        Assert.Equal(MonthName(target), cut.Find(".cls-period-label").TextContent.Trim());
    }

    [Fact]
    public void MonthQuery_Malformed_IsTheCurrentMonth()
    {
        var cut = RenderWithQuery(null, "next-month");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-month-grid")));
        Assert.Equal("month", cut.Find(".cls-shell").GetAttribute("data-view"));
    }

    [Fact]
    public void MonthQuery_OfAFarMonth_StillLoadsTheListsOwnWindow()
    {
        var windows = new List<(DateTimeOffset From, DateTimeOffset To)>();
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient(
            [SlotToday(OpenId, 10, 3, PublicClassStatus.Open)], onFetch: (from, to) => windows.Add((from, to))));

        NavigateWithQuery("month", new DateOnly(StudioNow.Year, StudioNow.Month, 1).AddMonths(6).ToString("yyyy-MM"));
        var cut = Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-period-label")));
        Assert.True(windows.Count >= 2, "the far month and the list's 30 days are two reads");
        var now = StudioClock.FromWallClock(StudioNow);
        Assert.Contains(windows, w => w.From <= now && w.To >= now.AddDays(29));
        Assert.NotEmpty(cut.FindAll(".cls-view--agenda .pcr"));
    }

    // #13364, board SpaceClassesMonth — the phone's «Список · Місяць»: two tabs, the month selected by default (D52-K29); «Місяць» opens the month grid,
    // «Список» gives the list back and reads its 30 days again.
    [Fact]
    public void PhoneTabs_AreListAndMonth_MonthSelected()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cls-tabs .seg-item").Count));
        var tabs = cut.FindAll(".cls-tabs .seg-item");
        Assert.Equal("false", tabs[0].GetAttribute("aria-checked"));
        Assert.Equal("true", tabs[1].GetAttribute("aria-checked"));
        Assert.NotEmpty(cut.FindAll(".cls-view--agenda"));
    }

    [Fact]
    public void PhoneTabs_Month_OpensTheMonth_AndList_GivesTheListBack()
    {
        var windows = new List<(DateTimeOffset From, DateTimeOffset To)>();
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient(
            [SlotToday(OpenId, 10, 3, PublicClassStatus.Open)], onFetch: (from, to) => windows.Add((from, to))));
        var cut = Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cls-tabs .seg-item").Count));

        cut.FindAll(".cls-tabs .seg-item")[1].Click();

        cut.WaitForAssertion(() => Assert.Equal("month", cut.Find(".cls-shell").GetAttribute("data-view")));
        Assert.Equal("true", cut.FindAll(".cls-tabs .seg-item")[1].GetAttribute("aria-checked"));
        Assert.Equal(MonthName(new DateOnly(StudioNow.Year, StudioNow.Month, 1)), cut.Find(".cls-period-label").TextContent.Trim());

        var readsBefore = windows.Count;
        cut.FindAll(".cls-tabs .seg-item")[0].Click();

        cut.WaitForAssertion(() => Assert.Equal("week", cut.Find(".cls-shell").GetAttribute("data-view")));
        Assert.Equal("true", cut.FindAll(".cls-tabs .seg-item")[0].GetAttribute("aria-checked"));
        var now = StudioClock.FromWallClock(StudioNow);
        Assert.True(windows.Count > readsBefore);
        Assert.Contains(windows.Skip(readsBefore), w => w.To >= now.AddDays(29));
        Assert.NotEmpty(cut.FindAll(".cls-view--agenda .pcr"));
    }

    [Fact]
    public void Switcher_OffersTwoSegments_WeekFirstAndActive_NoList()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cls-switcher button.seg-item").Count));
        Assert.Equal(["Week", "Month"], cut.FindAll(".cls-switcher button.seg-item").Select(b => b.TextContent.Trim()));
    }

    [Fact]
    public void ListRows_AreInTheDomWhatEverTheVisibleView_ForTheCrawlerAndThePhone()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--agenda .pcr")));
        SwitchTo(cut, 1); // Month
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-grid")));
        Assert.Single(cut.FindAll(".cls-view--agenda .pcr"));
    }

    [Fact]
    public void WeekView_RendersSevenColumns_WithABookableSlot()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        SwitchTo(cut, 0); // Week

        cut.WaitForAssertion(() => Assert.Equal(7, cut.FindAll(".cls-week-col").Count));
        Assert.Single(cut.FindAll(".cls-week-row"));
        Assert.Contains(cut.FindAll("a.cls-week-row"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{OpenId}");
    }

    [Fact]
    public void WeekRow_ShowsTheSameCapacityState_Full()
    {
        var cut = RenderPage(SlotToday(FullId, 10, 10, PublicClassStatus.Open)); // 0 left

        SwitchTo(cut, 0);

        // The capacity state is derived once and rendered identically in the week row.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-row--full")));
        // A full class still leads to the book route, which owns the waitlist, and says so in words.
        Assert.False(string.IsNullOrWhiteSpace(cut.Find(".cls-week-row--full .cls-week-seats").TextContent));
        Assert.Single(cut.FindAll("a.cls-week-row--full"));
    }

    // Board DeskSpaceClasses — the slot is time, title and the seats as text; the fill dots, the price, the button, the duration and the
    // teacher face of the old cell are not drawn.
    [Fact]
    public void WeekRow_DrawsTimeTitleAndSeatsAsText_Only()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open) with { InstructorName = "Ada Lovelace" });

        SwitchTo(cut, 0);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-row")));
        Assert.Contains("7", cut.Find(".cls-week-row .cls-week-seats").TextContent);
        Assert.NotEmpty(cut.Find(".cls-week-row .cls-week-time").TextContent);
        Assert.Empty(cut.FindAll(".cls-week-row .ffd--compact"));
        Assert.Empty(cut.FindAll(".cls-week-row .cls-price"));
        Assert.Empty(cut.FindAll(".cls-week-row .cls-book-btn"));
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

    // The week slot's tone is the month bar's tone: the same precedence, one helper (board DeskSpaceClasses).
    [Fact]
    public void WeekRow_CarriesTheCapacityToneTheMonthBarUses()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 9, PublicClassStatus.Open)); // 1 left: filling up

        SwitchTo(cut, 0);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-row--urgent")));
        SwitchTo(cut, 1);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-line--urgent")));
    }

    [Fact]
    public void MonthView_ShowsDayDensityLines_AndTappingADayOpensItsAgenda()
    {
        var cut = RenderPage(SlotToday(OpenId, 10, 3, PublicClassStatus.Open));

        SwitchTo(cut, 1); // Month

        cut.WaitForAssertion(() => Assert.Equal(42, cut.FindAll(".cls-month-cell").Count));
        Assert.Single(cut.FindAll(".cls-month-lines"));   // one day carries a class
        Assert.Single(cut.FindAll(".cls-month-line"));

        // Today is chosen; a second press closes its panel and a third opens it again.
        cut.FindAll(".cls-month-cell").First(c => c.QuerySelector(".cls-month-lines") is not null).Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".cls-month-panel")));
        cut.FindAll(".cls-month-cell").First(c => c.QuerySelector(".cls-month-lines") is not null).Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-month-panel .pcr")));
        Assert.Contains(cut.FindAll(".cls-month-panel a.pcr-chip"), a => a.GetAttribute("href") == $"/s/demo-studio/book/{OpenId}");
        // The tap-day panel renders the agenda row (#8390), so it carries the price on the pill too (#3391) — the month CELLS
        // show density lines only, which is why this is the month view's one price assertion.
        Assert.Equal("500 ₴", cut.Find(".cls-month-panel a.pcr-chip").TextContent);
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

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pcr")));
        Assert.Empty(cut.FindAll(".cls-map"));
    }

    [Fact]
    public void MapIsOmitted_WhenNoMapsKeyIsConfigured()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, null);
        var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pcr")));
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

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pcr")));
        Assert.Empty(cut.FindAll(".cls-map"));
        // The directions deep-link shares only the address dependency (#3522), not the key/probe — it
        // must keep rendering exactly as it does with no key configured at all.
        Assert.Contains(cut.FindAll(".cls-directions"),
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

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-directions")));
        var href = cut.FindAll(".cls-directions")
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

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pcr")));
        Assert.Empty(cut.FindAll(".cls-map"));
        Assert.Contains(cut.FindAll(".cls-directions"),
            a => a.GetAttribute("href")?.StartsWith("https://www.google.com/maps/dir/") == true);
    }

    [Fact]
    public void DirectionsLinkIsOmitted_WhenTenantHasNoStreetAddress()
    {
        var nap = new StudioNapProfile("Demo Studio", null, "Kyiv", null, null);
        var cut = RenderPageWithNap(nap, "test-browser-key", Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pcr")));
        Assert.DoesNotContain("maps/dir/", cut.Markup);
    }

    // A locality on its own must not become the destination: routing every address-less studio to its
    // city centre is worse than omitting the link, because it looks like it worked.
    [Fact]
    public void DirectionsDestination_IsStreetOnly_WhenLocalityIsAbsent()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", null, null, null);
        var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cls-directions")));
        var href = cut.FindAll(".cls-directions")
            .Select(a => a.GetAttribute("href"))
            .Single(h => h is not null && h.StartsWith("https://www.google.com/maps/dir/"));

        Assert.EndsWith(Uri.EscapeDataString("12 Khreshchatyk St"), href);
    }

    // The GBP link and the directions link are independent affordances: a tenant with an
    // address but no Business Profile still gets directions, which is the common case. Two tests rather
    // than one with two renders — bUnit refuses service registration after the first render.
    [Fact]
    public void DirectionsRendersAlone_WhenTenantHasNoBusinessProfile()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, null);
        var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-directions")));
        Assert.StartsWith("https://www.google.com/maps/dir/", cut.Find(".cls-directions").GetAttribute("href"));
    }

    [Fact]
    public void DirectionsAndGbpLink_BothRender_WhenBothAreAvailable()
    {
        var nap = new StudioNapProfile("Demo Studio", "12 Khreshchatyk St", "Kyiv", null, "https://maps.google.com/demo");
        var cut = RenderPageWithNap(nap, mapsApiKey: null, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.cls-gmaps")));
        var hrefs = cut.FindAll("a.cls-gmaps, a.cls-directions").Select(a => a.GetAttribute("href")).ToList();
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

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pcr")));
        Assert.Empty(cut.FindAll(".cfc"));
        Assert.Empty(cut.FindAll(".cfc-slot"));
    }

    [Fact]
    public void TwoInstructors_RendersInstructorFilter_ThatNarrowsToOneTeacher()
    {
        var adaId = Guid.NewGuid();
        var graceId = Guid.NewGuid();
        var cut = RenderPage(
            SlotWith(Guid.NewGuid(), adaId, "Ada Lovelace"),
            SlotWith(Guid.NewGuid(), graceId, "Grace Hopper"));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pcr").Count));
        Assert.Single(cut.FindAll(".cfc-slot"));

        cut.Find(".cfc-chip").Click();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".cfc-values--narrow .cfc-value").Count)); // Усі + 2 teachers

        cut.FindAll(".cfc-values--narrow .cfc-value").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr")));
        Assert.Contains("Ada Lovelace", cut.Markup);
        Assert.DoesNotContain("Grace Hopper", cut.Markup);
    }

    [Fact]
    public void ClearingFilter_ViaAll_RestoresEveryCard()
    {
        var cut = RenderPage(
            SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Ada Lovelace"),
            SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Grace Hopper"));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pcr").Count));
        cut.Find(".cfc-chip").Click();
        cut.FindAll(".cfc-values--narrow .cfc-value").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr")));

        cut.Find(".cfc-chip").Click();
        cut.FindAll(".cfc-values--narrow .cfc-value").Single(r => r.TextContent.TrimStart().StartsWith("All")).Click();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pcr").Count));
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

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".pcr").Count));
        Assert.Equal(2, cut.FindAll(".cfc-slot").Count); // instructor + discipline (both have >1 distinct value)

        cut.FindAll(".cfc-chip")[0].Click(); // instructor
        cut.FindAll(".cfc-values--narrow .cfc-value").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pcr").Count)); // Ada's two

        cut.FindAll(".cfc-chip")[1].Click(); // discipline
        cut.FindAll(".cfc-values--narrow .cfc-value").Single(r => r.TextContent.Contains("Yin")).Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr"))); // Ada AND Yin
    }

    // Board SpaceClassesFilterEmpty: a value that leaves nothing does not press, so the empty list is reached by keeping a choice while the days change.
    // Ada teaches in the month and not in the coming 30 days: in the list, the page says it is the filter and offers to drop it.
    [Fact]
    public void AChoiceThatLeavesTheListEmpty_SaysItIsTheFilter_AndOffersToDropIt()
    {
        PublicClassSlot[] SlotsFor(DateTimeOffset from, DateTimeOffset to)
        {
            var start = SlotWith(Guid.NewGuid()).StartUtc;
            var grace = SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Grace Hopper") with { StartUtc = start, EndUtc = start.AddHours(1) };
            return (to - from).TotalDays > 40
                ? [grace, SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Ada Lovelace") with { StartUtc = start, EndUtc = start.AddHours(1) }]
                : [grace];
        }
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient([], slotsPerWindow: SlotsFor));
        var cut = Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cfc-chip")));
        cut.Find(".cfc-chip").Click();
        cut.FindAll(".cfc-values--narrow .cfc-value").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();
        cut.FindAll(".cls-tabs button")[0].Click(); // «Список» of the phone

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--agenda .cls-empty--filter")));
        Assert.Empty(cut.FindAll(".cls-view--agenda .pcr"));
        Assert.Contains("No classes match this filter.", cut.Find(".cls-view--agenda").TextContent);
        Assert.Empty(cut.FindAll(".cls-view--agenda .cls-empty-action")); // the space HAS classes: no «nothing is planned», no way out of the page

        cut.Find(".cls-view--agenda .cls-empty-reset").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--agenda .pcr")));
        Assert.Empty(cut.FindAll(".cfc-chip--on"));
    }

    // #13725 (D52-K27, boards SpaceClassesFilter): a value carries the classes it leaves given the OTHER chips; one that leaves none does not press.
    [Fact]
    public void AValueCountsWhatItLeaves_GivenTheOtherChips_AndZeroDoesNotPress()
    {
        var adaId = Guid.NewGuid();
        var graceId = Guid.NewGuid();
        var cut = RenderPage(
            SlotWith(Guid.NewGuid(), adaId, "Ada Lovelace", "Vinyasa"),
            SlotWith(Guid.NewGuid(), adaId, "Ada Lovelace", "Vinyasa"),
            SlotWith(Guid.NewGuid(), adaId, "Ada Lovelace", "Yin"),
            SlotWith(Guid.NewGuid(), graceId, "Grace Hopper", "Yin"));

        cut.FindAll(".cfc-chip")[0].Click();
        Assert.Equal(["All 4", "Ada Lovelace 3", "Grace Hopper 1"], Values(cut));
        cut.Find(".cfc-values--narrow .cfc-value:nth-child(3)").Click(); // Grace

        cut.FindAll(".cfc-chip")[1].Click();
        Assert.Equal(["All 1", "Vinyasa 0", "Yin 1"], Values(cut)); // narrowed by the teacher, not by itself
        var none = cut.Find(".cfc-values--narrow .cfc-value:nth-child(2)");
        Assert.Equal("true", none.GetAttribute("aria-disabled"));

        none.Click();

        Assert.NotEmpty(cut.FindAll(".cfc-value")); // nothing chosen, the values stay open
        Assert.Single(cut.FindAll(".cfc-chip--on"));
    }

    // The two views count different days: the list the next 30, the grid its own week.
    [Fact]
    public void TheListAndTheWeek_EachCountTheirOwnDays()
    {
        var adaId = Guid.NewGuid();
        _openOnWeek = true;
        var farAway = SlotWith(Guid.NewGuid()).StartUtc.AddDays(19);
        var cut = RenderPage(
            SlotToday(adaId, 10, 3, PublicClassStatus.Open) with { InstructorId = adaId, InstructorName = "Ada Lovelace", StartUtc = farAway, EndUtc = farAway.AddHours(1) },
            SlotToday(Guid.NewGuid(), 10, 3, PublicClassStatus.Open) with { InstructorId = Guid.NewGuid(), InstructorName = "Grace Hopper", StartUtc = farAway, EndUtc = farAway.AddHours(1) });

        cut.Find(".cfc-chip").Click();

        Assert.Equal(["All 2", "Ada Lovelace 1", "Grace Hopper 1"], Values(cut));
        Assert.Equal(["All 0", "Ada Lovelace 0", "Grace Hopper 0"], Values(cut, "wide"));
    }

    [Fact]
    public void AChosenChip_CarriesItsValue_AndResetDropsEveryChoice()
    {
        var cut = RenderPage(
            SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Ada Lovelace"),
            SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Grace Hopper"));
        Assert.Equal("Teacher", cut.Find(".cfc-chip").TextContent.Trim());
        Assert.Equal("Teacher · All", cut.Find(".cfc-chip").GetAttribute("aria-label"));
        Assert.Empty(cut.FindAll(".cfc-reset"));

        cut.Find(".cfc-chip").Click();
        cut.FindAll(".cfc-values--narrow .cfc-value").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();

        Assert.Equal("Ada Lovelace", cut.Find(".cfc-chip--on").TextContent.Trim());
        Assert.Equal("Teacher · Ada Lovelace", cut.Find(".cfc-chip").GetAttribute("aria-label"));
        Assert.Empty(cut.FindAll(".cfc-value")); // the choice closes the values

        cut.Find(".cfc-reset").Click();

        Assert.Equal(2, cut.FindAll(".pcr").Count);
        Assert.Empty(cut.FindAll(".cfc-chip--on"));
        Assert.Empty(cut.FindAll(".cfc-reset"));
    }

    private static string[] Values(IRenderedComponent<StudioClassesPage> cut, string view = "narrow") =>
        [.. cut.FindAll($".cfc-values--{view} .cfc-value").Select(v => string.Join(' ', v.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))];

    // #5470 code review — two distinct halls sharing a display name (Hall.Create/Update enforce no
    // per-tenant name uniqueness) must render as TWO filter rows, not collapse into one, and selecting
    // either must not match the other's slots. Before the fix, the hall filter matched on HallName
    // alone and this scenario silently merged both rooms under one chip.
    [Fact]
    public void TwoHalls_SharingADisplayName_RenderAsDistinctRows_AndDoNotMergeWhenFiltered()
    {
        // #11449 — halls of one name are listed by their id, so «the first named Studio row» is the one with the smaller id, not the one the source happened to list first.
        var studioAId = new Guid("11111111-1111-1111-1111-111111111111");
        var studioBId = new Guid("22222222-2222-2222-2222-222222222222");
        var cut = RenderPage(
            SlotWith(Guid.NewGuid(), hallName: "Studio", hallId: studioBId) with { Title = "Room 2 class" },
            SlotWith(Guid.NewGuid(), hallName: "Studio", hallId: studioAId) with { Title = "Room 1 class" });

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".pcr").Count));
        Assert.Single(cut.FindAll(".cfc-slot")); // hall is the only dimension with >1 distinct value

        cut.Find(".cfc-chip").Click();
        // Усі + 2 halls — same-named halls must NOT collapse into one row.
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".cfc-values--narrow .cfc-value").Count));

        cut.FindAll(".cfc-values--narrow .cfc-value")[1].Click(); // the first named "Studio" row = studioAId

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr")));
        Assert.Contains("Room 1 class", cut.Markup);
        Assert.DoesNotContain("Room 2 class", cut.Markup);
    }

    // #11449 (L1) — the teacher filter reads in the Ukrainian alphabet: «Іван» after «Алла», not before it as the code point of І (U+0406) would put it.
    [Fact]
    public void TheTeacherFilter_IsOrderedByTheUkrainianAlphabet_NotByCodePoint()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("uk");
        try
        {
            var cut = RenderPage(
                SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Іван"),
                SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Алла"),
                SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Єва"));

            cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cfc-chip")));
            cut.Find(".cfc-chip").Click();

            cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".cfc-values--narrow .cfc-value").Count));
            Assert.Equal(["Алла 1", "Єва 1", "Іван 1"], Values(cut).Skip(1));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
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
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cfc-chip")));
        cut.Find(".cfc-chip").Click();
        cut.FindAll(".cfc-values--narrow .cfc-value").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();
        cut.WaitForAssertion(() => Assert.Contains("Ada Lovelace", cut.Find(".cfc-chip").TextContent));

        cut.FindAll(".cls-page-btn")[1].Click(); // next week

        cut.WaitForAssertion(() => Assert.Contains("Ada Lovelace", cut.Find(".cfc-chip").TextContent));
    }

    // A week fetch is 7 calendar days of the studio's zone, so across a DST change its elapsed length is
    // 7 days ± 1 hour — an exact `to - from == 7 days` check silently stops matching the week that holds
    // the change (Kyiv: last Sunday of March / October) and every slot for that window disappears.
    private static bool IsWeekWindow(DateTimeOffset from, DateTimeOffset to) =>
        Math.Abs((to - from).TotalHours - 7 * 24) <= 1;

    // #13725 (D52-K27): the person turned the week, not the filter. The chosen teacher has no class in the next week: the chip keeps the name,
    // the week says it is the filter, and one press brings the week's classes back.
    [Fact]
    public void PagingIntoAWeekWhereTheChosenTeacherHasNoClass_KeepsTheChoice_AndSaysItIsTheFilter()
    {
        PinClock(new DateTime(2027, 1, 11, 9, 0, 0)); // a Monday: the week's Tuesday is still to come
        var adaId = Guid.NewGuid();
        var graceId = Guid.NewGuid();

        // Slots stand inside whatever WINDOW is requested, not at "today": paging changes which week is fetched.
        DateTimeOffset? firstWeekFrom = null;
        PublicClassSlot[] SlotsFor(DateTimeOffset from, DateTimeOffset to)
        {
            if (!IsWeekWindow(from, to)) return [];
            var start = from.AddDays(1).AddHours(10);
            var grace = SlotWith(Guid.NewGuid(), graceId, "Grace Hopper") with { StartUtc = start, EndUtc = start.AddHours(1) };
            firstWeekFrom ??= from;
            return from == firstWeekFrom
                ? [SlotWith(Guid.NewGuid(), adaId, "Ada Lovelace") with { StartUtc = start, EndUtc = start.AddHours(1) }, grace]
                : [grace];
        }
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient([], slotsPerWindow: SlotsFor));
        var cut = Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));

        SwitchTo(cut, 0); // Week
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cfc-chip")));
        cut.Find(".cfc-chip").Click();
        cut.FindAll(".cfc-values--wide .cfc-value").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-row")));

        cut.FindAll(".cls-page-btn")[1].Click(); // next week — only Grace teaches here

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--week .cls-empty--filter")));
        Assert.Equal("Ada Lovelace", cut.Find(".cfc-chip--on").TextContent.Trim());
        cut.Find(".cfc-chip").Click();
        Assert.Equal(["All 1", "Ada Lovelace 0", "Grace Hopper 1"], Values(cut, "wide"));

        cut.Find(".cls-view--week .cls-empty-reset").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-week-row")));
        Assert.Empty(cut.FindAll(".cfc")); // one teacher left and nothing chosen: no filter to draw
    }

    // A week with no class at all is not the filter's doing: it keeps its own words.
    [Fact]
    public void AWeekWithNoClassesAtAll_KeepsItsOwnWords_ThoughAFilterIsOn()
    {
        PinClock(new DateTime(2027, 1, 11, 9, 0, 0)); // a Monday: the week's Tuesday is still to come
        DateTimeOffset? firstWeekFrom = null;
        PublicClassSlot[] SlotsFor(DateTimeOffset from, DateTimeOffset to)
        {
            if (!IsWeekWindow(from, to)) return [];
            firstWeekFrom ??= from;
            var start = from.AddDays(1).AddHours(10);
            return from != firstWeekFrom ? [] :
            [
                SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Ada Lovelace") with { StartUtc = start, EndUtc = start.AddHours(1) },
                SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Grace Hopper") with { StartUtc = start, EndUtc = start.AddHours(1) },
            ];
        }
        Services.AddSingleton<IPublicScheduleClient>(new FakePublicScheduleClient([], slotsPerWindow: SlotsFor));
        var cut = Render<StudioClassesPage>(p => p.Add(c => c.Slug, "demo-studio"));
        SwitchTo(cut, 0);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cfc-chip")));
        cut.Find(".cfc-chip").Click();
        cut.FindAll(".cfc-values--wide .cfc-value").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();

        cut.FindAll(".cls-page-btn")[1].Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cls-view--week .cls-empty-action")));
        Assert.Empty(cut.FindAll(".cls-empty--filter"));
        Assert.Single(cut.FindAll(".cfc-chip--on"));
    }

    [Fact]
    public void BookLink_CarriesNoFilterState_WhenAFilterIsActive()
    {
        var adaId = Guid.NewGuid();
        var cut = RenderPage(
            SlotWith(adaId, Guid.NewGuid(), "Ada Lovelace"),
            SlotWith(Guid.NewGuid(), Guid.NewGuid(), "Grace Hopper"));

        cut.Find(".cfc-chip").Click();
        cut.FindAll(".cfc-values--narrow .cfc-value").Single(r => r.TextContent.Contains("Ada Lovelace")).Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.pcr-chip")));
        var href = cut.Find("a.pcr-chip").GetAttribute("href");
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
            var avatar = cut.Find(".pub-desk-mark");
            // Two words, two initials — the page's existing StudioInitials rule, unchanged by #4086.
            Assert.Equal("DS", avatar.TextContent.Trim());
            Assert.Empty(cut.FindAll(".pub-desk-mark-img"));
        });
    }

    [Fact]
    public void Logo_HeaderShowsTheStudioMark_AtTheMediaRoute()
    {
        var nap = new StudioNapProfile("Demo Studio", null, null, null, null, LogoRef: "t.9f2c.a71b");

        var cut = RenderPageWithNap(nap, mapsApiKey: null);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("/media/t.9f2c.a71b", cut.Find(".pub-desk-mark-img").GetAttribute("src"));
            // The initials must be GONE, not merely covered — control for the assertion above.
            Assert.Equal(string.Empty, cut.Find(".pub-desk-mark").TextContent.Trim());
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
            Assert.Equal("/s/demo-studio", cut.Find("a.pub-desk-name-link").GetAttribute("href"));
            var avatar = cut.Find(".pub-desk-mark");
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
            var link = cut.FindAll(".cml-quiet > a.cls-calendar").FirstOrDefault(a => a.GetAttribute("href") == "https://flowos.in.ua/feeds/ical/AbCdEf123.ics");
            Assert.NotNull(link);
        });
    }

    [Fact]
    public void NoActiveFeed_RendersNoSubscribeLink_AndNoEnablePrompt()
    {
        var cut = RenderPageWithSubscribeUrl(null, Slot(OpenId, 10, 3, PublicClassStatus.Open));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".pcr")));
        Assert.DoesNotContain("/feeds/ical/", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("a.cls-calendar"));
    }
}
