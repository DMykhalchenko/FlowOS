using FlowOS.Modules.ContentHub.Domain.Aggregates;

namespace FlowOS.Modules.ContentHub.Application.Queries;

/// <summary>Read-only projection of a published page for the public, unauthenticated endpoint.</summary>
public sealed record PublicContentPageDto(
    string Slug,
    string Title,
    string Body,
    string Format,
    string? MetaTitle,
    string? MetaDescription,
    string? OgImageUrl,
    DateTimeOffset? PublishedAt)
{
    public static PublicContentPageDto From(ContentPage page) => new(
        page.Slug.Value,
        page.Title,
        page.Body.Value,
        page.Body.Format.ToString(),
        page.Seo.MetaTitle,
        page.Seo.MetaDescription,
        page.Seo.OgImageUrl,
        page.PublishedAt);
}
