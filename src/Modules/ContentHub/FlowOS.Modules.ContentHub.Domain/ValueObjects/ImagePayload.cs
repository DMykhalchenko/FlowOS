// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

public readonly record struct ImagePayload
{
    public const int AltMaxLength = 500;
    public const int CaptionMaxLength = 500;

    public string MediaRef { get; }
    public string AltText { get; }
    public string? Caption { get; }

    public ImagePayload(string mediaRef, string altText, string? caption)
    {
        if (string.IsNullOrWhiteSpace(mediaRef))
            throw new InvalidOperationException("content.block.image_required");
        if (string.IsNullOrWhiteSpace(altText))
            throw new InvalidOperationException("content.block.image_alt_required");
        if (altText.Length > AltMaxLength)
            throw new InvalidOperationException("content.block.image_alt_too_long");
        if (caption is not null && caption.Length > CaptionMaxLength)
            throw new InvalidOperationException("content.block.image_caption_too_long");
        MediaRef = mediaRef;
        AltText = altText;
        Caption = caption;
    }
}
