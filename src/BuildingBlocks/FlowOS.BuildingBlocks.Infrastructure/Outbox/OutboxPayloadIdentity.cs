// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;

namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

// #5987 — the ONLY thing ever read out of an OutboxMessage.Payload for display on the stuck-events
// page (docs/ui/pages/platform/outbox/spec.md → "What is rendered — and what is not"). A pure, generic
// scan rather than a per-event-type field mapping, deliberately: requiring Payload to carry a
// maintained mapping would make this page's own DoD another thing a new event type must remember to
// update, defeating the reason the outbox writes one raw log in the first place (ADR-0015).
public static class OutboxPayloadIdentity
{
    /// <summary>
    /// The first top-level property of <paramref name="payloadJson"/>, other than <c>TenantId</c>,
    /// whose value is either a Guid-parseable string or a single-property object shaped
    /// <c>{"Value": "&lt;guid&gt;"}</c> (the default serialization of a <c>readonly record struct
    /// Id(Guid Value)</c> value object). Never recurses past that one level, and never treats a
    /// non-Guid string as a candidate. Returns <c>null</c> when no such property exists or the payload
    /// cannot be parsed.
    /// </summary>
    public static Guid? TryExtractSubjectId(string payloadJson)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(payloadJson);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return null;

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (string.Equals(property.Name, "TenantId", StringComparison.Ordinal))
                    continue;

                if (TryAsGuid(property.Value, out var guid))
                    return guid;
            }

            return null;
        }
    }

    private static bool TryAsGuid(JsonElement value, out Guid guid)
    {
        if (value.ValueKind == JsonValueKind.String && Guid.TryParse(value.GetString(), out guid))
            return true;

        if (value.ValueKind == JsonValueKind.Object)
        {
            JsonElement? single = null;
            var propertyCount = 0;
            foreach (var inner in value.EnumerateObject())
            {
                propertyCount++;
                if (propertyCount > 1)
                    break;
                if (string.Equals(inner.Name, "Value", StringComparison.Ordinal))
                    single = inner.Value;
            }

            if (propertyCount == 1 && single is { ValueKind: JsonValueKind.String } v
                && Guid.TryParse(v.GetString(), out guid))
                return true;
        }

        guid = default;
        return false;
    }
}
