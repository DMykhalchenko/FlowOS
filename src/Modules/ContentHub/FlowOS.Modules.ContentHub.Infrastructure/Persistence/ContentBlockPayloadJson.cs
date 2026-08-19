// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Infrastructure.Persistence;

// System.Text.Json cannot rehydrate a `readonly record struct` whose properties are get-only: for a
// struct it always selects the implicit parameterless constructor and then silently skips every
// property without a setter. Serialization still writes the real values, so a round-trip returns the
// right number of items with every field empty — a saved gallery reloaded as blank inputs and a
// published page rendering <img src=".../media/"> (#4089). Both payloads are rebuilt through their
// own domain constructors here, so a stored row is validated on read rather than trusted.
internal static class ContentBlockPayloadJson
{
    private sealed record ImagePayloadJson(string MediaRef, string AltText, string? Caption);

    private sealed record GalleryItemJson(string MediaRef, string AltText, string? Caption);

    internal static string? SerializeImage(ImagePayload? payload) =>
        payload is null
            ? null
            : JsonSerializer.Serialize(
                new ImagePayloadJson(payload.Value.MediaRef, payload.Value.AltText, payload.Value.Caption),
                (JsonSerializerOptions?)null);

    internal static ImagePayload? DeserializeImage(string? stored)
    {
        if (stored is null) return null;
        var json = JsonSerializer.Deserialize<ImagePayloadJson>(stored, (JsonSerializerOptions?)null);
        return json is null ? null : new ImagePayload(json.MediaRef, json.AltText, json.Caption);
    }

    internal static string? SerializeGallery(GalleryPayload? payload) =>
        payload is null
            ? null
            : JsonSerializer.Serialize(
                // `default(GalleryPayload)` bypasses the constructor's `?? []`, so Items can be null here
                // even though no call path constructs one today.
                (payload.Value.Items ?? [])
                    .Select(i => new GalleryItemJson(i.MediaRef, i.AltText, i.Caption))
                    .ToList(),
                (JsonSerializerOptions?)null);

    internal static GalleryPayload? DeserializeGallery(string? stored)
    {
        if (stored is null) return null;
        var items = JsonSerializer.Deserialize<List<GalleryItemJson>>(stored, (JsonSerializerOptions?)null);
        return new GalleryPayload(items is null
            ? []
            : items.Select(i => new GalleryItem(i.MediaRef, i.AltText, i.Caption)).ToList());
    }
}
