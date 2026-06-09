using FlowOS.Modules.ContentHub.Domain.Aggregates;

namespace FlowOS.Modules.ContentHub.Application.Queries;

/// <summary>Full content-page projection for the admin editor.</summary>
public sealed record ContentPageDto(
    Guid Id,
    string Slug,
    string Title,
    string Body,
    string Format,
    string? MetaTitle,
    string? MetaDescription,
    string? OgImageUrl,
    string Status,
    DateTimeOffset? PublishedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static ContentPageDto From(ContentPage page) => new(
        page.Id.Value,
        page.Slug.Value,
        page.Title,
        page.Body.Value,
        page.Body.Format.ToString(),
        page.Seo.MetaTitle,
        page.Seo.MetaDescription,
        page.Seo.OgImageUrl,
        page.Status.ToString(),
        page.PublishedAt,
        page.CreatedAt,
        page.UpdatedAt);
}
