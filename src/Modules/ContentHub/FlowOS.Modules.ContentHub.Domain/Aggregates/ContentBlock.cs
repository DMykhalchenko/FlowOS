// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Aggregates;

public sealed class ContentBlock
{
    public BlockId Id { get; private set; }
    public int Order { get; private set; }
    public BlockType BlockType { get; private set; }

    public HeadingPayload? Heading { get; private set; }
    public RichTextPayload? RichText { get; private set; }
    public CtaPayload? Cta { get; private set; }
    public EmbedPayload? Embed { get; private set; }
    public ImagePayload? Image { get; private set; }
    public GalleryPayload? Gallery { get; private set; }

    private ContentBlock() { }

    public static ContentBlock CreateHeading(int order, HeadingPayload payload) =>
        new() { Id = BlockId.New(), Order = order, BlockType = BlockType.Heading, Heading = payload };

    public static ContentBlock CreateRichText(int order, RichTextPayload payload) =>
        new() { Id = BlockId.New(), Order = order, BlockType = BlockType.RichText, RichText = payload };

    public static ContentBlock CreateCta(int order, CtaPayload payload) =>
        new() { Id = BlockId.New(), Order = order, BlockType = BlockType.Cta, Cta = payload };

    public static ContentBlock CreateEmbed(int order, EmbedPayload payload) =>
        new() { Id = BlockId.New(), Order = order, BlockType = BlockType.Embed, Embed = payload };

    public static ContentBlock CreateImage(int order, ImagePayload payload) =>
        new() { Id = BlockId.New(), Order = order, BlockType = BlockType.Image, Image = payload };

    public static ContentBlock CreateGallery(int order, GalleryPayload payload) =>
        new() { Id = BlockId.New(), Order = order, BlockType = BlockType.Gallery, Gallery = payload };
}
