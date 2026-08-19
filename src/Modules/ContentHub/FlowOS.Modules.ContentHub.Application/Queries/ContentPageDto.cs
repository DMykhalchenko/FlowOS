// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;

namespace FlowOS.Modules.ContentHub.Application.Queries;

public sealed record ContentPageDto(
    Guid Id,
    string Slug,
    string Title,
    IReadOnlyList<ContentBlockDto> Blocks,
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
        page.Blocks.Select(ContentBlockDto.From).ToList(),
        page.Seo.MetaTitle,
        page.Seo.MetaDescription,
        page.Seo.OgImageUrl,
        page.Status.ToString(),
        page.PublishedAt,
        page.CreatedAt,
        page.UpdatedAt);

    public static ContentPageDto From(PlatformContentPage page) => new(
        page.Id.Value,
        page.Slug.Value,
        page.Title,
        page.Blocks.Select(ContentBlockDto.From).ToList(),
        page.Seo.MetaTitle,
        page.Seo.MetaDescription,
        page.Seo.OgImageUrl,
        page.Status.ToString(),
        page.PublishedAt,
        page.CreatedAt,
        page.UpdatedAt);
}
