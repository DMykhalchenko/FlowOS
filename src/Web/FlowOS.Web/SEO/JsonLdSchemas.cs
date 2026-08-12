using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using FlowOS.BuildingBlocks.Domain.Monetary;

namespace FlowOS.Web.SEO;

internal static class JsonLdSchemas
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = false };

    internal static string LocalBusiness(
        string name,
        string url,
        string? streetAddress = null,
        string? addressLocality = null,
        string? telephone = null,
        string? hasMap = null)
    {
        var obj = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "LocalBusiness",
            ["name"] = name,
            ["url"] = url,
        };

        if (streetAddress is not null || addressLocality is not null)
        {
            var address = new JsonObject { ["@type"] = "PostalAddress" };
            if (streetAddress is not null) address["streetAddress"] = streetAddress;
            if (addressLocality is not null) address["addressLocality"] = addressLocality;
            obj["address"] = address;
        }

        if (telephone is not null) obj["telephone"] = telephone;
        if (hasMap is not null) obj["hasMap"] = hasMap;

        return obj.ToJsonString(Indented);
    }

    internal static string Person(string name, string url, IReadOnlyList<string> disciplines)
    {
        var obj = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "Person",
            ["name"] = name,
            ["url"] = url,
        };
        if (disciplines.Count > 0)
            obj["knowsAbout"] = new JsonArray(disciplines.Select(d => JsonValue.Create(d)).ToArray<JsonNode?>());
        return obj.ToJsonString(Indented);
    }

    internal static string Event(
        string name,
        DateTimeOffset startDate,
        DateTimeOffset endDate,
        string eventUrl,
        string organizerName,
        string organizerUrl)
    {
        var obj = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "Event",
            ["name"] = name,
            ["startDate"] = startDate.ToString("O"),
            ["endDate"] = endDate.ToString("O"),
            ["url"] = eventUrl,
            ["eventStatus"] = "https://schema.org/EventScheduled",
            ["eventAttendanceMode"] = "https://schema.org/OfflineEventAttendanceMode",
            ["organizer"] = new JsonObject
            {
                ["@type"] = "Organization",
                ["name"] = organizerName,
                ["url"] = organizerUrl,
            },
        };
        return obj.ToJsonString(Indented);
    }

    internal static string BreadcrumbList(IReadOnlyList<(string Name, string Url)> items)
    {
        var elements = items.Select((item, i) => (JsonNode?)new JsonObject
        {
            ["@type"] = "ListItem",
            ["position"] = i + 1,
            ["name"] = item.Name,
            ["item"] = item.Url,
        }).ToArray();

        var obj = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "BreadcrumbList",
            ["itemListElement"] = new JsonArray(elements),
        };
        return obj.ToJsonString(Indented);
    }

    // schema.org writes a price as a bare number in the machine's format, with the currency in its own
    // field — deliberately NOT PublicPriceDisplay's «888 ₴», which is the human form. One source (the
    // projection's PriceKopecks), two renderings, so the card and the crawler cannot disagree (#3963).
    private const string Currency = "UAH";

    internal static string ServiceList(string studioName, string studioUrl, IReadOnlyList<PublicServiceOffering> services)
    {
        // Grouped by title, the same collapse the caller used to do with Distinct(): a studio runs the same
        // class many times a week and a crawler wants the OFFERING, not the calendar. One title can still
        // carry several prices (a weekday and a weekend rate), and picking one of them would be a false
        // claim about the other — so a split price becomes an AggregateOffer, which is the field schema.org
        // has for exactly this, rather than a silent choice.
        var elements = services
            .GroupBy(s => s.Title, StringComparer.Ordinal)
            .Select((group, i) => (JsonNode?)new JsonObject
            {
                ["@type"] = "ListItem",
                ["position"] = i + 1,
                ["item"] = new JsonObject
                {
                    ["@type"] = "Service",
                    ["name"] = group.Key,
                    ["provider"] = new JsonObject
                    {
                        ["@type"] = "LocalBusiness",
                        ["name"] = studioName,
                        ["url"] = studioUrl,
                    },
                    ["offers"] = Offers(group.Select(s => s.PriceKopecks ?? 0).ToList()),
                },
            }).ToArray();

        var obj = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "ItemList",
            ["itemListElement"] = new JsonArray(elements),
        };
        return obj.ToJsonString(Indented);
    }

    private static JsonObject Offers(IReadOnlyList<long> kopecks)
    {
        var low = kopecks.Min();
        var high = kopecks.Max();

        if (low == high)
        {
            return new JsonObject
            {
                ["@type"] = "Offer",
                ["price"] = Price(low),
                ["priceCurrency"] = Currency,
            };
        }

        return new JsonObject
        {
            ["@type"] = "AggregateOffer",
            ["lowPrice"] = Price(low),
            ["highPrice"] = Price(high),
            ["priceCurrency"] = Currency,
        };
    }

    // Invariant culture is not a style choice: a comma decimal separator on a Ukrainian-locale request
    // would make the number unparseable to a crawler, and nothing on the page would look wrong.
    private static string Price(long kopecks) =>
        Money.FromKopecks(kopecks).Uah.ToString("0.00", CultureInfo.InvariantCulture);
}
