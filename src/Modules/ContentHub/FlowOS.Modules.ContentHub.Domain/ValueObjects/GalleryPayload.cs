// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

public readonly record struct GalleryPayload
{
    public IReadOnlyList<GalleryItem> Items { get; }

    public GalleryPayload(IReadOnlyList<GalleryItem> items)
    {
        Items = items ?? [];
    }
}
