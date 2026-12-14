// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.Json.Nodes;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Webhooks;

// What leaves the platform: the event's name and time and internal identifiers from a fixed list. No person, name or
// amount: an app reads details, within its scopes, through the API.
public static class WebhookBody
{
    private static readonly string[] Identifiers =
    [
        "ScheduleId", "SlotId", "SeriesId", "HallId", "BlockId", "BookingId", "EntryId", "WaitlistEntryId", "PurchaseId",
        "MembershipId", "PlanId", "OccurrenceId", "OrderId", "ProductId", "LeaseId",
    ];

    // Null for a payload that is not a JSON object: a throw would re-run every other handler of the same message.
    public static string? From(string eventName, OutboxMessage message)
    {
        var data = new JsonObject();
        using var payload = TryParse(message.Payload);
        if (payload is not { RootElement.ValueKind: JsonValueKind.Object })
            return null;

        foreach (var name in Identifiers)
        {
            if (payload.RootElement.TryGetProperty(name, out var value) && IdOf(value) is { } id)
                data[char.ToLowerInvariant(name[0]) + name[1..]] = id.ToString();
        }

        return new JsonObject
        {
            ["id"] = message.Id.ToString(),
            ["event"] = eventName,
            ["occurredAt"] = message.OccurredAtUtc.ToString("O"),
            ["data"] = data,
        }.ToJsonString();
    }

    private static JsonDocument? TryParse(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Guid? IdOf(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("Value", out var inner))
            value = inner;
        return value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id) ? id : null;
    }
}
