using FlowOS.Modules.ContentHub.Domain.Aggregates;

namespace FlowOS.Modules.ContentHub.Application.Queries;

public sealed record PublicContentPageDto(
    string Slug,
    string Title,
    IReadOnlyList<ContentBlockDto> Blocks,
    string? MetaTitle,
    string? MetaDescription,
    string? OgImageUrl,
    DateTimeOffset? PublishedAt)
{
    public static PublicContentPageDto From(ContentPage page) => new(
        page.Slug.Value,
        page.Title,
        page.Blocks.Select(ContentBlockDto.From).ToList(),
        page.Seo.MetaTitle,
        page.Seo.MetaDescription,
        page.Seo.OgImageUrl,
        page.PublishedAt);

    public static PublicContentPageDto From(PlatformContentPage page) => new(
        page.Slug.Value,
        page.Title,
        page.Blocks.Select(ContentBlockDto.From).ToList(),
        page.Seo.MetaTitle,
        page.Seo.MetaDescription,
        page.Seo.OgImageUrl,
        page.PublishedAt);
}
