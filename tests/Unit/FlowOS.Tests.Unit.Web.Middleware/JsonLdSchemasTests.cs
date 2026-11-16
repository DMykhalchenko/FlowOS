using System.Globalization;
using System.Text.Json;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Scheduling;
using FlowOS.Web.SEO;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class JsonLdSchemasTests
{
    private static JsonDocument Parse(string json) => JsonDocument.Parse(json);

    // ── LocalBusiness ──────────────────────────────────────────────────────

    [Fact]
    public void LocalBusiness_includes_context_type_name_url()
    {
        var json = JsonLdSchemas.LocalBusiness("Yoga Studio", "https://example.com/s/yoga/classes");
        var doc = Parse(json).RootElement;

        Assert.Equal("https://schema.org", doc.GetProperty("@context").GetString());
        Assert.Equal("LocalBusiness", doc.GetProperty("@type").GetString());
        Assert.Equal("Yoga Studio", doc.GetProperty("name").GetString());
        Assert.Equal("https://example.com/s/yoga/classes", doc.GetProperty("url").GetString());
    }

    // ── Person (inside ProfilePage, #9977 — the full property set is in PersonProfilePageJsonLdTests) ──

    [Fact]
    public void ProfilePage_wraps_the_person_with_knowsAbout()
    {
        var json = JsonLdSchemas.ProfilePage(new JsonLdSchemas.PersonFacts("Anna Koval", "https://example.com/p/anna", null, null, ["Йога", "Пілатес"], [], []));
        var doc = Parse(json).RootElement;

        Assert.Equal("ProfilePage", doc.GetProperty("@type").GetString());
        var person = doc.GetProperty("mainEntity");
        Assert.Equal("Person", person.GetProperty("@type").GetString());
        Assert.Equal("Anna Koval", person.GetProperty("name").GetString());
        Assert.Equal(["Йога", "Пілатес"], person.GetProperty("knowsAbout").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public void ProfilePage_omits_knowsAbout_when_no_disciplines()
    {
        var json = JsonLdSchemas.ProfilePage(new JsonLdSchemas.PersonFacts("Anna Koval", "https://example.com/p/anna", null, null, [], [], []));

        Assert.False(Parse(json).RootElement.GetProperty("mainEntity").TryGetProperty("knowsAbout", out _));
    }

    // ── Event ──────────────────────────────────────────────────────────────

    [Fact]
    public void Event_names_the_class_with_the_studios_offset_and_the_organiser_by_id()
    {
        var detail = new PublicSlotDetail(
            Guid.NewGuid(), "Morning Flow", new DateTimeOffset(2026, 6, 15, 7, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 6, 15, 8, 0, 0, TimeSpan.Zero), 10, 4, "Yoga Studio",
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId.New(), default, 30_000);
        var context = new JsonLdSchemas.EventListContext(
            "https://example.com", "yoga", JsonLdSchemas.BusinessId("https://example.com", "yoga"), "Yoga Studio", "1 Main St", "Kyiv", "Europe/Kyiv", DateTimeOffset.UnixEpoch);

        var doc = Parse(JsonLdSchemas.Event(detail, context)).RootElement;

        Assert.Equal("https://schema.org", doc.GetProperty("@context").GetString());
        Assert.Equal("Event", doc.GetProperty("@type").GetString());
        Assert.Equal("Morning Flow", doc.GetProperty("name").GetString());
        Assert.Equal("2026-06-15T10:00:00+03:00", doc.GetProperty("startDate").GetString());
        Assert.Equal("https://example.com/yoga#business".Replace("/yoga#", "/s/yoga#"), doc.GetProperty("organizer").GetProperty("@id").GetString());
    }

    // ── Event: Offer.validFrom (#10148, owner 11.11: A + B) ────────────────────

    private static JsonElement EventOffer(DateTimeOffset? published, DateTimeOffset? studioOpens)
    {
        var detail = new PublicSlotDetail(
            Guid.NewGuid(), "Morning Flow", new DateTimeOffset(2026, 6, 15, 7, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 6, 15, 8, 0, 0, TimeSpan.Zero), 10, 4, "Yoga Studio",
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId.New(), default, 30_000, BookingOpenedAtUtc: published);
        var context = new JsonLdSchemas.EventListContext(
            "https://example.com", "yoga", JsonLdSchemas.BusinessId("https://example.com", "yoga"), "Yoga Studio", "1 Main St", "Kyiv", "Europe/Kyiv", DateTimeOffset.UnixEpoch, studioOpens);

        return Parse(JsonLdSchemas.Event(detail, context)).RootElement.GetProperty("offers");
    }

    [Fact]
    public void Event_offer_says_validFrom_from_the_moment_the_class_was_published()
    {
        var offer = EventOffer(new DateTimeOffset(2026, 6, 1, 9, 30, 0, TimeSpan.Zero), null);

        Assert.Equal("2026-06-01T12:30:00+03:00", offer.GetProperty("validFrom").GetString());
    }

    [Fact]
    public void Event_offer_says_validFrom_from_the_day_the_studio_opens_while_its_gate_is_closed()
    {
        var offer = EventOffer(null, new DateTimeOffset(2026, 6, 10, 6, 0, 0, TimeSpan.Zero));

        Assert.Equal("2026-06-10T09:00:00+03:00", offer.GetProperty("validFrom").GetString());
    }

    [Fact]
    public void Event_offer_takes_the_later_of_the_two_when_both_are_known()
    {
        var studioLater = EventOffer(new DateTimeOffset(2026, 6, 1, 9, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 6, 10, 6, 0, 0, TimeSpan.Zero));
        var publishedLater = EventOffer(new DateTimeOffset(2026, 6, 12, 9, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 6, 10, 6, 0, 0, TimeSpan.Zero));

        Assert.Equal("2026-06-10T09:00:00+03:00", studioLater.GetProperty("validFrom").GetString());
        Assert.Equal("2026-06-12T12:00:00+03:00", publishedLater.GetProperty("validFrom").GetString());
    }

    [Fact]
    public void Event_offer_has_no_validFrom_when_neither_fact_is_known_it_is_never_invented()
    {
        var offer = EventOffer(null, null);

        Assert.False(offer.TryGetProperty("validFrom", out _));
        Assert.Equal("https://schema.org/InStock", offer.GetProperty("availability").GetString());
    }

    // ── BreadcrumbList ─────────────────────────────────────────────────────

    [Fact]
    public void BreadcrumbList_positions_are_one_based_and_sequential()
    {
        var json = JsonLdSchemas.BreadcrumbList([
            ("Home", "https://example.com/"),
            ("Classes", "https://example.com/s/yoga/classes"),
        ]);
        var doc = Parse(json).RootElement;

        Assert.Equal("BreadcrumbList", doc.GetProperty("@type").GetString());
        var items = doc.GetProperty("itemListElement").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal(1, items[0].GetProperty("position").GetInt32());
        Assert.Equal(2, items[1].GetProperty("position").GetInt32());
        Assert.Equal("Home", items[0].GetProperty("name").GetString());
        Assert.Equal("Classes", items[1].GetProperty("name").GetString());
    }

    // ── ServiceList ────────────────────────────────────────────────────────

    private static string ServiceListOf(params PublicServiceOffering[] services) =>
        JsonLdSchemas.ServiceList("Yoga Studio", "https://example.com/s/yoga/classes", services);

    private static JsonElement FirstOffer(string json) =>
        Parse(json).RootElement
            .GetProperty("itemListElement").EnumerateArray().First()
            .GetProperty("item").GetProperty("offers");

    [Fact]
    public void ServiceList_wraps_services_with_provider_reference()
    {
        var json = ServiceListOf(new PublicServiceOffering("Morning Flow", 88800), new PublicServiceOffering("Evening Stretch", 50000));
        var doc = Parse(json).RootElement;

        Assert.Equal("ItemList", doc.GetProperty("@type").GetString());
        var items = doc.GetProperty("itemListElement").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal("Service", items[0].GetProperty("item").GetProperty("@type").GetString());
        Assert.Equal("Morning Flow", items[0].GetProperty("item").GetProperty("name").GetString());
        Assert.Equal("Yoga Studio", items[0].GetProperty("item").GetProperty("provider").GetProperty("name").GetString());
        Assert.Equal(1, items[0].GetProperty("position").GetInt32());
        Assert.Equal(2, items[1].GetProperty("position").GetInt32());
    }

    [Fact]
    public void ServiceList_carries_the_price_as_an_Offer_in_UAH()
    {
        var offers = FirstOffer(ServiceListOf(new PublicServiceOffering("Morning Flow", 88800)));

        Assert.Equal("Offer", offers.GetProperty("@type").GetString());
        Assert.Equal("888.00", offers.GetProperty("price").GetString());
        Assert.Equal("UAH", offers.GetProperty("priceCurrency").GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    public void ServiceList_prices_a_free_class_at_zero(long? priceKopecks)
    {
        var offers = FirstOffer(ServiceListOf(new PublicServiceOffering("Open Practice", priceKopecks)));

        Assert.Equal("Offer", offers.GetProperty("@type").GetString());
        Assert.Equal("0.00", offers.GetProperty("price").GetString());
    }

    [Fact]
    public void ServiceList_collapses_repeats_of_one_title_into_one_service()
    {
        var json = ServiceListOf(new PublicServiceOffering("Morning Flow", 88800), new PublicServiceOffering("Morning Flow", 88800));
        var items = Parse(json).RootElement.GetProperty("itemListElement").EnumerateArray().ToList();

        Assert.Single(items);
        Assert.Equal("Offer", items[0].GetProperty("item").GetProperty("offers").GetProperty("@type").GetString());
    }

    [Fact]
    public void ServiceList_spans_a_split_price_rather_than_picking_one()
    {
        var offers = FirstOffer(ServiceListOf(new PublicServiceOffering("Morning Flow", 50000), new PublicServiceOffering("Morning Flow", 88800)));

        Assert.Equal("AggregateOffer", offers.GetProperty("@type").GetString());
        Assert.Equal("500.00", offers.GetProperty("lowPrice").GetString());
        Assert.Equal("888.00", offers.GetProperty("highPrice").GetString());
        Assert.Equal("UAH", offers.GetProperty("priceCurrency").GetString());
        Assert.False(offers.TryGetProperty("price", out _));
    }

    // A comma decimal separator is unparseable to a crawler and looks like nothing is wrong on the page.
    [Fact]
    public void ServiceList_writes_the_price_invariantly_under_a_comma_decimal_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("uk-UA");
        try
        {
            Assert.Equal("888.00", FirstOffer(ServiceListOf(new PublicServiceOffering("Morning Flow", 88800))).GetProperty("price").GetString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void All_schemas_produce_valid_json()
    {
        var schemas = new[]
        {
            JsonLdSchemas.LocalBusiness("N", "https://example.com"),
            JsonLdSchemas.ProfilePage(new JsonLdSchemas.PersonFacts("N", "https://example.com", null, null, ["Yoga"], [], [])),
            JsonLdSchemas.Event(
                new PublicSlotDetail(Guid.NewGuid(), "N", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddHours(1), 1, 1, "Org", FlowOS.BuildingBlocks.Domain.Tenancy.TenantId.New(), default, null),
                new JsonLdSchemas.EventListContext("https://example.com", "s", "https://example.com/s/s#business", "Org", null, null, "Europe/Kyiv", DateTimeOffset.UnixEpoch)),
            JsonLdSchemas.BreadcrumbList([("Home", "https://example.com")]),
            JsonLdSchemas.ServiceList("N", "https://example.com", [new PublicServiceOffering("Svc", 12345)]),
            JsonLdSchemas.MembershipOffers("https://example.com/s/s#business", [MembershipPlan("N", 56000)]),
        };

        foreach (var s in schemas)
            Assert.NotNull(Parse(s));
    }

    // ── MembershipOffers (#3740) ──────────────────────────────────────────

    private static MembershipPlanDto MembershipPlan(string name, long priceKopecks, int visitCount = 8, bool isUnlimited = false, int validityDays = 60) =>
        new(Guid.NewGuid(), name, visitCount, isUnlimited, validityDays, priceKopecks, IsActive: true);

    private const string BusinessId = "https://example.com/s/s#business";

    // DEC-413 item 2 — the memberships are the space's offers: makesOffer on its @id, a bare Offer per plan, no free-standing ItemList.
    [Fact]
    public void MembershipOffers_are_makesOffer_on_the_business_id_one_bare_Offer_per_plan()
    {
        var root = Parse(JsonLdSchemas.MembershipOffers(BusinessId, [MembershipPlan("Абонемент 8", 560000), MembershipPlan("Безліміт", 900000)])).RootElement;

        Assert.Equal(BusinessId, root.GetProperty("@id").GetString());
        Assert.False(root.TryGetProperty("itemListElement", out _));
        var offers = root.GetProperty("makesOffer").EnumerateArray().ToList();
        Assert.Equal(2, offers.Count);
        Assert.Equal("Offer", offers[0].GetProperty("@type").GetString());
        Assert.Equal("Абонемент 8", offers[0].GetProperty("name").GetString());
        Assert.Equal("5600.00", offers[0].GetProperty("price").GetString());
        Assert.Equal("UAH", offers[0].GetProperty("priceCurrency").GetString());
    }

    // No collapsing: unlike ServiceList's repeated class titles, each plan row IS its own distinct
    // offering — two plans that happen to share a name (e.g. renamed mid-catalog) stay two Offers.
    [Fact]
    public void MembershipOffers_does_not_collapse_plans_sharing_a_name()
    {
        var json = JsonLdSchemas.MembershipOffers(BusinessId, [MembershipPlan("Абонемент", 100000), MembershipPlan("Абонемент", 200000)]);

        Assert.Equal(2, Parse(json).RootElement.GetProperty("makesOffer").GetArrayLength());
    }

    [Fact]
    public void MembershipOffers_writes_the_price_invariantly_under_a_comma_decimal_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("uk-UA");
        try
        {
            var json = JsonLdSchemas.MembershipOffers(BusinessId, [MembershipPlan("Абонемент 8", 560000)]);
            var price = Parse(json).RootElement.GetProperty("makesOffer")[0].GetProperty("price").GetString();
            Assert.Equal("5600.00", price);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
