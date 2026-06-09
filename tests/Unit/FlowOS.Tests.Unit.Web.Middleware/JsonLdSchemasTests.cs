using System.Text.Json;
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

    // ── Person ─────────────────────────────────────────────────────────────

    [Fact]
    public void Person_includes_disciplines_as_knowsAbout()
    {
        var json = JsonLdSchemas.Person("Anna Koval", "https://example.com/p/anna", ["Yoga", "Pilates"]);
        var doc = Parse(json).RootElement;

        Assert.Equal("Person", doc.GetProperty("@type").GetString());
        Assert.Equal("Anna Koval", doc.GetProperty("name").GetString());
        var knows = doc.GetProperty("knowsAbout").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains("Yoga", knows);
        Assert.Contains("Pilates", knows);
    }

    [Fact]
    public void Person_omits_knowsAbout_when_no_disciplines()
    {
        var json = JsonLdSchemas.Person("Anna Koval", "https://example.com/p/anna", []);
        var doc = Parse(json).RootElement;

        Assert.False(doc.TryGetProperty("knowsAbout", out _));
    }

    // ── Event ──────────────────────────────────────────────────────────────

    [Fact]
    public void Event_includes_iso8601_dates_and_organizer()
    {
        var start = new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);
        var end = new DateTimeOffset(2026, 6, 15, 11, 0, 0, TimeSpan.Zero);
        var json = JsonLdSchemas.Event("Morning Flow", start, end,
            "https://example.com/s/yoga/book/abc",
            "Yoga Studio", "https://example.com/s/yoga/classes");
        var doc = Parse(json).RootElement;

        Assert.Equal("Event", doc.GetProperty("@type").GetString());
        Assert.Equal("Morning Flow", doc.GetProperty("name").GetString());
        Assert.Contains("2026-06-15", doc.GetProperty("startDate").GetString());
        Assert.Contains("2026-06-15", doc.GetProperty("endDate").GetString());
        Assert.Equal("Yoga Studio", doc.GetProperty("organizer").GetProperty("name").GetString());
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

    [Fact]
    public void ServiceList_wraps_services_with_provider_reference()
    {
        var json = JsonLdSchemas.ServiceList("Yoga Studio", "https://example.com/s/yoga/classes", ["Morning Flow", "Evening Stretch"]);
        var doc = Parse(json).RootElement;

        Assert.Equal("ItemList", doc.GetProperty("@type").GetString());
        var items = doc.GetProperty("itemListElement").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal("Service", items[0].GetProperty("item").GetProperty("@type").GetString());
        Assert.Equal("Morning Flow", items[0].GetProperty("item").GetProperty("name").GetString());
        Assert.Equal("Yoga Studio", items[0].GetProperty("item").GetProperty("provider").GetProperty("name").GetString());
    }

    [Fact]
    public void All_schemas_produce_valid_json()
    {
        var schemas = new[]
        {
            JsonLdSchemas.LocalBusiness("N", "https://example.com"),
            JsonLdSchemas.Person("N", "https://example.com", ["Yoga"]),
            JsonLdSchemas.Event("N", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1), "https://example.com", "Org", "https://example.com"),
            JsonLdSchemas.BreadcrumbList([("Home", "https://example.com")]),
            JsonLdSchemas.ServiceList("N", "https://example.com", ["Svc"]),
        };

        foreach (var s in schemas)
            Assert.NotNull(Parse(s));
    }
}
