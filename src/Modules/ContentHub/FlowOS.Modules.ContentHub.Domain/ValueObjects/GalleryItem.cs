// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

public readonly record struct GalleryItem
{
    public string MediaRef { get; }
    public string AltText { get; }
    public string? Caption { get; }

    public GalleryItem(string mediaRef, string altText, string? caption)
    {
        if (string.IsNullOrWhiteSpace(mediaRef))
            throw new InvalidOperationException("content.block.image_required");
        if (string.IsNullOrWhiteSpace(altText))
            throw new InvalidOperationException("content.block.image_alt_required");
        MediaRef = mediaRef;
        AltText = altText;
        Caption = caption;
    }
}
