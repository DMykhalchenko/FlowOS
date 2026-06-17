using FlowOS.Modules.ContentHub.Domain.Aggregates;

namespace FlowOS.Modules.ContentHub.Application.Queries;

public sealed record ContentBlockDto(
    Guid Id,
    int Order,
    string BlockType,
    string? HeadingText,
    int? HeadingLevel,
    string? Markdown,
    string? CtaLabel,
    string? CtaUrl,
    string? EmbedUrl,
    string? EmbedCaption)
{
    public static ContentBlockDto From(ContentBlock block) => new(
        block.Id.Value,
        block.Order,
        block.BlockType.ToString(),
        block.Heading?.Text,
        block.Heading?.Level,
        block.RichText?.Markdown,
        block.Cta?.Label,
        block.Cta?.Url,
        block.Embed?.Url,
        block.Embed?.Caption);
}
