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
    string? EmbedUrl,
    string? EmbedCaption)
{
    public ContentBlock ToBlock() => BlockType switch
    {
        "Heading" => ContentBlock.CreateHeading(Order,
            new HeadingPayload(HeadingText ?? string.Empty, HeadingLevel ?? 2)),
        "RichText" => ContentBlock.CreateRichText(Order,
            new RichTextPayload(Markdown ?? string.Empty)),
        "Cta" => ContentBlock.CreateCta(Order,
            new CtaPayload(CtaLabel ?? string.Empty, CtaUrl ?? string.Empty)),
        "Embed" => ContentBlock.CreateEmbed(Order,
            new EmbedPayload(EmbedUrl ?? string.Empty, EmbedCaption)),
        _ => throw new InvalidOperationException("content.block.unknown_type")
    };
}
