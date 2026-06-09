using System.Text.Json;
using System.Text.Json.Nodes;

namespace FlowOS.Web.SEO;

internal static class JsonLdSchemas
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = false };

    internal static string LocalBusiness(string name, string url)
    {
        var obj = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "LocalBusiness",
            ["name"] = name,
            ["url"] = url,
        };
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

    internal static string ServiceList(string studioName, string studioUrl, IReadOnlyList<string> serviceTitles)
    {
        var elements = serviceTitles.Select((title, i) => (JsonNode?)new JsonObject
        {
            ["@type"] = "ListItem",
            ["position"] = i + 1,
            ["item"] = new JsonObject
            {
                ["@type"] = "Service",
                ["name"] = title,
                ["provider"] = new JsonObject
                {
                    ["@type"] = "LocalBusiness",
                    ["name"] = studioName,
                    ["url"] = studioUrl,
                },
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
}
