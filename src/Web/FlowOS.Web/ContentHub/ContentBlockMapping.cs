using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;

namespace FlowOS.Web.ContentHub;

public static class ContentBlockMapping
{
    public static ContentBlockEditorItem ToEditorItem(this ContentBlockDto dto) => new()
    {
        ExistingId = dto.Id,
        BlockType = dto.BlockType,
        Order = dto.Order,
        HeadingText = dto.HeadingText,
        HeadingLevel = dto.HeadingLevel ?? 2,
        Markdown = dto.Markdown,
        CtaLabel = dto.CtaLabel,
        CtaUrl = dto.CtaUrl,
        EmbedUrl = dto.EmbedUrl,
        EmbedCaption = dto.EmbedCaption
    };

    public static ContentBlockRequest ToRequest(this ContentBlockEditorItem item) => new(
        item.BlockType,
        item.Order,
        item.BlockType == "Heading" ? item.HeadingText : null,
        item.BlockType == "Heading" ? item.HeadingLevel : null,
        item.BlockType == "RichText" ? item.Markdown : null,
        item.BlockType == "Cta" ? item.CtaLabel : null,
        item.BlockType == "Cta" ? item.CtaUrl : null,
        item.BlockType == "Embed" ? item.EmbedUrl : null,
        item.BlockType == "Embed" ? item.EmbedCaption : null);
}
