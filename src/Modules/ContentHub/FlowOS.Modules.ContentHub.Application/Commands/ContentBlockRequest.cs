// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Commands;

public sealed record ContentBlockRequest(
    string BlockType,
    int Order,
    string? HeadingText,
    int? HeadingLevel,
    string? Markdown,
    string? CtaLabel,
    string? CtaUrl,
    TenantFact? CtaTenantFact,
    string? EmbedUrl,
    string? EmbedCaption,
    string? ImageMediaRef,
    string? ImageAltText,
    string? ImageCaption,
    IReadOnlyList<GalleryItemRequest>? GalleryItems)
{
    public ContentBlock ToBlock() => BlockType switch
    {
        "Heading" => ContentBlock.CreateHeading(Order,
            new HeadingPayload(HeadingText ?? string.Empty, HeadingLevel ?? 2)),
        "RichText" => ContentBlock.CreateRichText(Order,
            new RichTextPayload(Markdown ?? string.Empty)),
        "Cta" => ContentBlock.CreateCta(Order,
            CtaTenantFact is { } fact
                ? CtaPayload.AddressingFact(CtaLabel ?? string.Empty, fact)
                : CtaPayload.Literal(CtaLabel ?? string.Empty, CtaUrl ?? string.Empty)),
        "Embed" => ContentBlock.CreateEmbed(Order,
            EmbedPayload.Video(EmbedUrl ?? string.Empty, EmbedCaption)),
        "Image" => ContentBlock.CreateImage(Order,
            new ImagePayload(ImageMediaRef ?? string.Empty, ImageAltText ?? string.Empty, ImageCaption)),
        "Gallery" => ContentBlock.CreateGallery(Order,
            new GalleryPayload((GalleryItems ?? [])
                .Select(g => new GalleryItem(g.MediaRef, g.AltText, g.Caption))
                .ToList())),
        _ => throw new InvalidOperationException("content.block.unknown_type")
    };
}
