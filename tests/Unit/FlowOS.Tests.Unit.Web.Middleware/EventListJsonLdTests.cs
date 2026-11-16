// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.SEO;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #9977, baseline §5 — Event as an ItemList on /s/{slug}/classes, for the classes of the next 14 days (cap 30): the start and end with the studio's offset, the attendance mode from the class's format, a location (a Place with the
// address, or a VirtualLocation whose url is the BOOKING page), an Offer with UAH and availability, the organiser by the business's @id, a performer only when the teacher may be named. A property with no data is omitted.
public sealed class EventListJsonLdTests
{
    private const string Origin = "https://flowos.in.ua";
    private static readonly DateTimeOffset Now = new(2026, 11, 10, 8, 0, 0, TimeSpan.Zero);

    private static JsonLdSchemas.EventListContext Context(string? street = "вул. Тестова, 1", string? locality = "Київ", string zone = "Europe/Kyiv") =>
        new(Origin, "syntez", JsonLdSchemas.BusinessId(Origin, "syntez"), "Синтез", street, locality, zone, Now);

    private static PublicClassSlot Slot(
        double hoursFromNow = 24, string format = "InPerson", long? price = 35_000, int capacity = 10, int booked = 3, string? teacher = "Маргарита", bool nameable = true,
        string? hall = "Світла зала", string? image = null, string? description = null, PublicClassStatus status = PublicClassStatus.Open) =>
        new(Guid.NewGuid(), "Ранкова Хатха", Now.AddHours(hoursFromNow), Now.AddHours(hoursFromNow + 1), capacity, booked, status, price, teacher, image, description,
            HallName: hall, Format: format, InstructorNameableInMarkup: nameable);

    // One class as the Event the page of ONE event carries (the same builder the booking page uses): wrapped as a list of one item so the per-property assertions below read it the way they always did.
    private static string? EventsOf(IReadOnlyList<PublicClassSlot> slots, JsonLdSchemas.EventListContext context)
    {
        var events = JsonLdSchemas.UpcomingInWindow(slots, context.NowUtc).OrderBy(x => x.StartUtc).Take(JsonLdSchemas.MaxEvents)
            .Select((x, i) => (System.Text.Json.Nodes.JsonNode?)new System.Text.Json.Nodes.JsonObject { ["position"] = i + 1, ["item"] = JsonLdSchemas.EventObject(JsonLdSchemas.ClassEventFacts.From(x), context) }).ToArray();
        return events.Length == 0 ? null : new System.Text.Json.Nodes.JsonObject { ["itemListElement"] = new System.Text.Json.Nodes.JsonArray(events) }.ToJsonString();
    }

    private static JsonElement Single(string? json) => JsonDocument.Parse(json!).RootElement.GetProperty("itemListElement")[0].GetProperty("item");

    // #10316 — with the space's trial policy on, each priced Event carries the first-class price as a second Offer, named as the page names it, with the same url and availability.
    [Fact]
    public void WithAFirstClassOffer_APricedEventCarriesTwoOffers()
    {
        var context = Context() with { FirstClass = new JsonLdSchemas.FirstClassOfferFacts("Перше заняття — 150 ₴", 15_000) };

        var offers = Single(EventsOf([Slot(price: 35_000)], context)).GetProperty("offers");

        Assert.Equal(JsonValueKind.Array, offers.ValueKind);
        Assert.Equal(2, offers.GetArrayLength());
        Assert.Equal("350", offers[0].GetProperty("price").GetString());
        Assert.False(offers[0].TryGetProperty("name", out _));
        Assert.Equal("150", offers[1].GetProperty("price").GetString());
        Assert.Equal("Перше заняття — 150 ₴", offers[1].GetProperty("name").GetString());
        Assert.Equal("UAH", offers[1].GetProperty("priceCurrency").GetString());
        Assert.Equal(offers[0].GetProperty("url").GetString(), offers[1].GetProperty("url").GetString());
        Assert.Equal(offers[0].GetProperty("availability").GetString(), offers[1].GetProperty("availability").GetString());
    }

    [Fact]
    public void AFreeFirstClass_IsAnOfferAtZero()
    {
        var context = Context() with { FirstClass = new JsonLdSchemas.FirstClassOfferFacts("Перше заняття безкоштовно", 0) };

        Assert.Equal("0", Single(EventsOf([Slot()], context)).GetProperty("offers")[1].GetProperty("price").GetString());
    }

    [Fact]
    public void WithoutAFirstClassOffer_TheOfferStaysOne() =>
        Assert.Equal(JsonValueKind.Object, Single(EventsOf([Slot()], Context())).GetProperty("offers").ValueKind);

    [Fact]
    public void AnUnpricedClass_HasNoOffer_EvenWithAFirstClassOffer()
    {
        var context = Context() with { FirstClass = new JsonLdSchemas.FirstClassOfferFacts("Перше заняття — 150 ₴", 15_000) };

        Assert.False(Single(EventsOf([Slot(price: null)], context)).TryGetProperty("offers", out _));
    }

    // DEC-413 item 1 — a LIST names the classes but carries no Event objects: a class's own address (/s/{slug}/book/{id}) is closed by robots.txt, and Google's event experience reads a page of ONE event.
    // Each item names the class and leads to the space's public classes page.
    [Fact]
    public void ItIsAnItemListOfNamedItems_InTheOrderOfTheirStart_EachLeadingToTheSpacesClassesPage_AndNoEvent()
    {
        var json = JsonLdSchemas.EventList([Slot(48), Slot(24), Slot(72)], Context())!;
        var list = JsonDocument.Parse(json).RootElement;

        Assert.Equal("ItemList", list.GetProperty("@type").GetString());
        var items = list.GetProperty("itemListElement").EnumerateArray().ToList();
        Assert.Equal([1, 2, 3], items.Select(i => i.GetProperty("position").GetInt32()));
        Assert.All(items, i =>
        {
            Assert.Equal("ListItem", i.GetProperty("@type").GetString());
            Assert.Equal("Ранкова Хатха", i.GetProperty("name").GetString());
            Assert.Equal($"{Origin}/s/syntez/classes", i.GetProperty("url").GetString());
            Assert.False(i.TryGetProperty("item", out _));
        });
        Assert.DoesNotContain("\"Event\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("/book/", json, StringComparison.Ordinal);
    }

    [Fact]
    public void ItNamesOnlyTheNext14Days_AtMost30_AndOnlyOpenClasses()
    {
        var inWindow = Enumerable.Range(0, 40).Select(i => Slot(1 + i)).ToList();
        var beyond = Slot(14 * 24 + 5);
        var past = Slot(-3);
        var cancelled = Slot(10, status: PublicClassStatus.Cancelled);

        var json = JsonLdSchemas.EventList([.. inWindow, beyond, past, cancelled], Context())!;

        Assert.Equal(30, JsonDocument.Parse(json).RootElement.GetProperty("itemListElement").GetArrayLength());
        Assert.Null(JsonLdSchemas.EventList([beyond, past, cancelled], Context()));
        Assert.Null(JsonLdSchemas.EventList([], Context()));
    }

    [Theory]
    [InlineData("2026-11-10T08:00:00Z", "2026-11-10T10:00:00+02:00")]
    [InlineData("2026-07-10T08:00:00Z", "2026-07-10T11:00:00+03:00")]
    public void TheStartCarriesTheStudiosOwnOffer_WinterAndSummer(string utc, string expected)
    {
        var start = DateTimeOffset.Parse(utc);
        var context = Context() with { NowUtc = start.AddHours(-2) };
        var slot = new PublicClassSlot(Guid.NewGuid(), "Хатха", start, start.AddHours(1), 10, 0, PublicClassStatus.Open, null);

        Assert.Equal(expected, Single(EventsOf([slot], context)).GetProperty("startDate").GetString());
    }

    [Theory]
    [InlineData("InPerson", "OfflineEventAttendanceMode")]
    [InlineData("Online", "OnlineEventAttendanceMode")]
    [InlineData("Hybrid", "MixedEventAttendanceMode")]
    public void TheAttendanceModeComesFromTheFormat(string format, string expected) =>
        Assert.Equal($"https://schema.org/{expected}", Single(EventsOf([Slot(format: format)], Context())).GetProperty("eventAttendanceMode").GetString());

    [Fact]
    public void AClassInARoom_HasAPlaceWithTheAddress_AndNoVirtualLocation()
    {
        var location = Single(EventsOf([Slot()], Context())).GetProperty("location");

        Assert.Equal("Place", location.GetProperty("@type").GetString());
        Assert.Equal("Синтез, Світла зала", location.GetProperty("name").GetString());
        Assert.Equal("вул. Тестова, 1", location.GetProperty("address").GetProperty("streetAddress").GetString());
        Assert.Equal("UA", location.GetProperty("address").GetProperty("addressCountry").GetString());
    }

    [Fact]
    public void AnOnlineClass_HasAVirtualLocationWhoseUrlIsTheBookingPage_AndNoPlace()
    {
        var slot = Slot(format: "Online");
        var location = Single(EventsOf([slot], Context())).GetProperty("location");

        Assert.Equal("VirtualLocation", location.GetProperty("@type").GetString());
        Assert.Equal($"{Origin}/s/syntez/book/{slot.Id}", location.GetProperty("url").GetString());
    }

    [Fact]
    public void AHybridClass_HasBoth_ThePlaceAndTheVirtualLocation()
    {
        var types = Single(EventsOf([Slot(format: "Hybrid")], Context())).GetProperty("location").EnumerateArray().Select(l => l.GetProperty("@type").GetString());

        Assert.Equal(["Place", "VirtualLocation"], types);
    }

    [Fact]
    public void AClassWithNoAddressData_StillHasAPlace_ButNoAddress_BecauseGoogleRequiresALocation()
    {
        var location = Single(EventsOf([Slot(hall: null)], Context(street: null, locality: null))).GetProperty("location");

        Assert.Equal("Place", location.GetProperty("@type").GetString());
        Assert.Equal("Синтез", location.GetProperty("name").GetString());
        Assert.False(location.TryGetProperty("address", out _));
    }

    [Theory]
    [InlineData(35_000, "350", 10, 3, "InStock")]
    [InlineData(0, "0", 10, 3, "InStock")]
    [InlineData(35_050, "350.5", 10, 10, "SoldOut")]
    public void TheOfferHasThePriceInHryvnias_AndAvailabilityFromTheFreePlaces(long kopecks, string price, int capacity, int booked, string availability)
    {
        var slot = Slot(price: kopecks, capacity: capacity, booked: booked);
        var offer = Single(EventsOf([slot], Context())).GetProperty("offers");

        Assert.Equal("Offer", offer.GetProperty("@type").GetString());
        Assert.Equal(price, offer.GetProperty("price").GetString());
        Assert.Equal("UAH", offer.GetProperty("priceCurrency").GetString());
        Assert.Equal($"https://schema.org/{availability}", offer.GetProperty("availability").GetString());
        Assert.Equal($"{Origin}/s/syntez/book/{slot.Id}", offer.GetProperty("url").GetString());
    }

    [Fact]
    public void TheOrganiserIsTheBusinessById_AndTheEventUrlIsTheBookingPage()
    {
        var slot = Slot();
        var item = Single(EventsOf([slot], Context()));

        Assert.Equal("https://flowos.in.ua/s/syntez#business", item.GetProperty("organizer").GetProperty("@id").GetString());
        Assert.Equal($"{Origin}/s/syntez/book/{slot.Id}", item.GetProperty("url").GetString());
    }

    [Fact]
    public void ThePerformerIsNamedOnlyWhenTheTeacherMayBeNamedInMarkup()
    {
        Assert.Equal("Маргарита", Single(EventsOf([Slot(nameable: true)], Context())).GetProperty("performer").GetProperty("name").GetString());
        Assert.False(Single(EventsOf([Slot(nameable: false)], Context())).TryGetProperty("performer", out _));
        Assert.False(Single(EventsOf([Slot(teacher: null)], Context())).TryGetProperty("performer", out _));
    }

    [Fact]
    public void APropertyWithNoData_IsOmitted_NeverEmitted()
    {
        var item = Single(EventsOf([Slot(price: null, teacher: null)], Context()));

        foreach (var absent in new[] { "offers", "performer", "image", "description" })
            Assert.False(item.TryGetProperty(absent, out _), $"{absent} must be omitted when there is no data");
    }

    [Fact]
    public void ThePictureAndTheDescriptionAreCarried_TheStoredMediaPathMadeAbsolute()
    {
        var item = Single(EventsOf([Slot(image: "/media/hall-photo", description: "М'яка практика для початківців")], Context()));

        Assert.Equal($"{Origin}/media/hall-photo", item.GetProperty("image").GetString());
        Assert.Equal("М'яка практика для початківців", item.GetProperty("description").GetString());
    }

    // ── ONE class on its own booking page (#9977): the same rules as an item of the list ──

    private static JsonElement Booked(string format = "InPerson", int capacity = 10, int available = 7, string? teacher = "Маргарита", bool nameable = true, long? price = 35_000)
    {
        var detail = new FlowOS.Web.Scheduling.PublicSlotDetail(
            Guid.NewGuid(), "Ранкова Хатха", Now.AddHours(24), Now.AddHours(25), capacity, available, "Синтез", FlowOS.BuildingBlocks.Domain.Tenancy.TenantId.New(), default, price,
            InstructorName: teacher, Format: format, InstructorNameableInMarkup: nameable, ImageUrl: "/media/cover", Description: "М'яка практика");
        return JsonDocument.Parse(JsonLdSchemas.Event(detail, Context())).RootElement;
    }

    [Theory]
    [InlineData("InPerson", "OfflineEventAttendanceMode")]
    [InlineData("Online", "OnlineEventAttendanceMode")]
    [InlineData("Hybrid", "MixedEventAttendanceMode")]
    public void TheBookingPageEvent_SaysTheRealAttendanceMode_NotOfflineForEveryClass(string format, string expected) =>
        Assert.Equal($"https://schema.org/{expected}", Booked(format).GetProperty("eventAttendanceMode").GetString());

    [Fact]
    public void TheBookingPageEvent_OfAnOnlineClass_HasAVirtualLocationOnTheBookingPage_AndNothingThatLooksLikeAMeetingLink()
    {
        var doc = Booked("Online");

        var location = doc.GetProperty("location");
        Assert.Equal("VirtualLocation", location.GetProperty("@type").GetString());
        Assert.Contains("/s/syntez/book/", location.GetProperty("url").GetString());
        Assert.DoesNotContain("meet", doc.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("zoom", doc.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheBookingPageEvent_HasTheLocationTheOfferThePerformerAndThePicture()
    {
        var doc = Booked();

        Assert.Equal("Place", doc.GetProperty("location").GetProperty("@type").GetString());
        Assert.Equal("350", doc.GetProperty("offers").GetProperty("price").GetString());
        Assert.Equal("https://schema.org/InStock", doc.GetProperty("offers").GetProperty("availability").GetString());
        Assert.Equal("Маргарита", doc.GetProperty("performer").GetProperty("name").GetString());
        Assert.Equal($"{Origin}/media/cover", doc.GetProperty("image").GetString());
        Assert.Equal("М'яка практика", doc.GetProperty("description").GetString());
        Assert.Equal("https://flowos.in.ua/s/syntez#business", doc.GetProperty("organizer").GetProperty("@id").GetString());
    }

    [Fact]
    public void TheBookingPageEvent_ASoldOutClassIsSoldOut_AndAHiddenTeacherIsNotNamed()
    {
        Assert.Equal("https://schema.org/SoldOut", Booked(available: 0).GetProperty("offers").GetProperty("availability").GetString());
        Assert.False(Booked(nameable: false).TryGetProperty("performer", out _));
    }
}
