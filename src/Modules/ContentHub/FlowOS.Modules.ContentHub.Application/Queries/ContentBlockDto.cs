// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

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
    TenantFact? CtaTenantFact,
    string? EmbedUrl,
    string? EmbedCaption,
    string? ImageMediaRef,
    string? ImageAltText,
    string? ImageCaption,
    IReadOnlyList<GalleryItemDto>? GalleryItems)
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
        block.Cta?.Fact,
        block.Embed?.Url,
        block.Embed?.Caption,
        block.Image?.MediaRef,
        block.Image?.AltText,
        block.Image?.Caption,
        block.Gallery?.Items.Select(g => new GalleryItemDto(g.MediaRef, g.AltText, g.Caption)).ToList());
}
